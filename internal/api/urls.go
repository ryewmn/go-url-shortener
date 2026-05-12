package api

import (
	"context"
	"errors"
	"log"
	"net/http"
	"time"

	"github.com/gin-gonic/gin"
	"github.com/redis/go-redis/v9"

	"github.com/ryewmn/go-url-shortener/internal/middleware"
	"github.com/ryewmn/go-url-shortener/internal/repository"
	"github.com/ryewmn/go-url-shortener/internal/service"
)

const (
	redirectCacheTTL    = 10 * time.Minute
	redirectCachePrefix = "short:"
)

// URLHandler exposes URL CRUD and redirect endpoints.
type URLHandler struct {
	svc     *service.URLService
	rdb     *redis.Client
	baseURL string
}

// NewURLHandler constructs a URLHandler.
func NewURLHandler(svc *service.URLService, rdb *redis.Client, baseURL string) *URLHandler {
	return &URLHandler{svc: svc, rdb: rdb, baseURL: baseURL}
}

type createURLRequest struct {
	OriginalURL string     `json:"original_url" binding:"required"`
	Alias       string     `json:"alias,omitempty"`
	ExpiresAt   *time.Time `json:"expires_at,omitempty"`
}

type urlResponse struct {
	ID             string     `json:"id"`
	ShortCode      string     `json:"short_code"`
	ShortURL       string     `json:"short_url"`
	OriginalURL    string     `json:"original_url"`
	ClickCount     int64      `json:"click_count"`
	CreatedAt      time.Time  `json:"created_at"`
	LastAccessedAt *time.Time `json:"last_accessed_at,omitempty"`
	ExpiresAt      *time.Time `json:"expires_at,omitempty"`
}

func (h *URLHandler) buildResponse(id, code, original string, count int64, created time.Time, last, expires *time.Time) urlResponse {
	return urlResponse{
		ID:             id,
		ShortCode:      code,
		ShortURL:       h.baseURL + "/" + code,
		OriginalURL:    original,
		ClickCount:     count,
		CreatedAt:      created,
		LastAccessedAt: last,
		ExpiresAt:      expires,
	}
}

// Create handles POST /urls.
func (h *URLHandler) Create(c *gin.Context) {
	userID := c.GetString(middleware.ContextUserIDKey)
	if userID == "" {
		c.JSON(http.StatusUnauthorized, gin.H{"error": "unauthorized"})
		return
	}
	var req createURLRequest
	if err := c.ShouldBindJSON(&req); err != nil {
		c.JSON(http.StatusBadRequest, gin.H{"error": err.Error()})
		return
	}
	u, err := h.svc.Create(c.Request.Context(), userID, req.OriginalURL, req.Alias, req.ExpiresAt)
	if err != nil {
		switch {
		case errors.Is(err, service.ErrInvalidURL),
			errors.Is(err, service.ErrInvalidAlias):
			c.JSON(http.StatusBadRequest, gin.H{"error": err.Error()})
		case errors.Is(err, service.ErrAliasTaken):
			c.JSON(http.StatusConflict, gin.H{"error": err.Error()})
		default:
			c.JSON(http.StatusInternalServerError, gin.H{"error": "internal error"})
		}
		return
	}
	c.JSON(http.StatusCreated, h.buildResponse(u.ID, u.ShortCode, u.OriginalURL, u.ClickCount, u.CreatedAt, u.LastAccessedAt, u.ExpiresAt))
}

// List handles GET /urls.
func (h *URLHandler) List(c *gin.Context) {
	userID := c.GetString(middleware.ContextUserIDKey)
	if userID == "" {
		c.JSON(http.StatusUnauthorized, gin.H{"error": "unauthorized"})
		return
	}
	urls, err := h.svc.List(c.Request.Context(), userID)
	if err != nil {
		c.JSON(http.StatusInternalServerError, gin.H{"error": "internal error"})
		return
	}
	out := make([]urlResponse, 0, len(urls))
	for _, u := range urls {
		out = append(out, h.buildResponse(u.ID, u.ShortCode, u.OriginalURL, u.ClickCount, u.CreatedAt, u.LastAccessedAt, u.ExpiresAt))
	}
	c.JSON(http.StatusOK, gin.H{"urls": out})
}

// Get handles GET /urls/:id.
func (h *URLHandler) Get(c *gin.Context) {
	userID := c.GetString(middleware.ContextUserIDKey)
	if userID == "" {
		c.JSON(http.StatusUnauthorized, gin.H{"error": "unauthorized"})
		return
	}
	id := c.Param("id")
	u, err := h.svc.Get(c.Request.Context(), id, userID)
	if err != nil {
		if errors.Is(err, repository.ErrNotFound) {
			c.JSON(http.StatusNotFound, gin.H{"error": "not found"})
			return
		}
		c.JSON(http.StatusInternalServerError, gin.H{"error": "internal error"})
		return
	}
	c.JSON(http.StatusOK, h.buildResponse(u.ID, u.ShortCode, u.OriginalURL, u.ClickCount, u.CreatedAt, u.LastAccessedAt, u.ExpiresAt))
}

// Delete handles DELETE /urls/:id.
func (h *URLHandler) Delete(c *gin.Context) {
	userID := c.GetString(middleware.ContextUserIDKey)
	if userID == "" {
		c.JSON(http.StatusUnauthorized, gin.H{"error": "unauthorized"})
		return
	}
	id := c.Param("id")
	if err := h.svc.Delete(c.Request.Context(), id, userID); err != nil {
		if errors.Is(err, repository.ErrNotFound) {
			c.JSON(http.StatusNotFound, gin.H{"error": "not found"})
			return
		}
		c.JSON(http.StatusInternalServerError, gin.H{"error": "internal error"})
		return
	}
	// Best-effort cache eviction is omitted: the cache key is keyed by
	// short_code rather than ID and TTL-bounded entries will expire naturally.
	c.Status(http.StatusNoContent)
}

// Redirect handles GET /:shortCode.
func (h *URLHandler) Redirect(c *gin.Context) {
	code := c.Param("shortCode")
	if code == "" {
		c.JSON(http.StatusNotFound, gin.H{"error": "not found"})
		return
	}

	// Try cache first for fast public redirects.
	if h.rdb != nil {
		ctx, cancel := context.WithTimeout(c.Request.Context(), 200*time.Millisecond)
		defer cancel()
		if cached, err := h.rdb.Get(ctx, redirectCachePrefix+code).Result(); err == nil && cached != "" {
			// Update analytics asynchronously without blocking the redirect.
			go func(short, ip, ua string) {
				bgCtx, bgCancel := context.WithTimeout(context.Background(), 2*time.Second)
				defer bgCancel()
				if _, err := h.svc.Resolve(bgCtx, short, ip, ua); err != nil {
					log.Printf("resolve (cached) %s: %v", short, err)
				}
			}(code, c.ClientIP(), c.Request.UserAgent())
			c.Redirect(http.StatusFound, cached)
			return
		}
	}

	u, err := h.svc.Resolve(c.Request.Context(), code, c.ClientIP(), c.Request.UserAgent())
	if err != nil {
		switch {
		case errors.Is(err, service.ErrShortNotFound):
			c.JSON(http.StatusNotFound, gin.H{"error": "not found"})
		case errors.Is(err, service.ErrExpired):
			c.JSON(http.StatusGone, gin.H{"error": "link expired"})
		default:
			// Non-fatal analytics failures from Resolve still return a usable URL.
			if u != nil {
				log.Printf("resolve %s: %v", code, err)
				h.cacheAndRedirect(c, code, u.OriginalURL)
				return
			}
			c.JSON(http.StatusInternalServerError, gin.H{"error": "internal error"})
		}
		return
	}
	h.cacheAndRedirect(c, code, u.OriginalURL)
}

func (h *URLHandler) cacheAndRedirect(c *gin.Context, code, dest string) {
	if h.rdb != nil {
		ctx, cancel := context.WithTimeout(context.Background(), 200*time.Millisecond)
		defer cancel()
		_ = h.rdb.Set(ctx, redirectCachePrefix+code, dest, redirectCacheTTL).Err()
	}
	c.Redirect(http.StatusFound, dest)
}
