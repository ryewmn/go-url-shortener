package service

import (
	"context"
	"crypto/rand"
	"errors"
	"net/url"
	"strings"
	"time"

	"github.com/ryewmn/go-url-shortener/internal/models"
	"github.com/ryewmn/go-url-shortener/internal/repository"
)

// URL service errors.
var (
	ErrInvalidURL    = errors.New("invalid URL")
	ErrInvalidAlias  = errors.New("invalid alias")
	ErrAliasTaken    = errors.New("alias already taken")
	ErrGenFailed     = errors.New("failed to generate unique short code")
	ErrShortNotFound = errors.New("short code not found")
	ErrExpired       = errors.New("link expired")
)

const (
	shortCodeLen     = 7
	shortCodeCharset = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789"
	maxGenAttempts   = 8
	maxAliasLen      = 32
	minAliasLen      = 3
)

// URLService handles URL creation, lookup, and analytics.
type URLService struct {
	urls   repository.URLRepository
	clicks repository.ClickRepository
}

// NewURLService constructs a URLService.
func NewURLService(urls repository.URLRepository, clicks repository.ClickRepository) *URLService {
	return &URLService{urls: urls, clicks: clicks}
}

// Create stores a new shortened URL. If alias is empty, a random short code is
// generated; otherwise the alias is validated and used directly.
func (s *URLService) Create(ctx context.Context, userID, originalURL, alias string, expiresAt *time.Time) (*models.URL, error) {
	if err := ValidateURL(originalURL); err != nil {
		return nil, err
	}

	var code string
	if alias != "" {
		if err := ValidateAlias(alias); err != nil {
			return nil, err
		}
		exists, err := s.urls.ExistsShortCode(ctx, alias)
		if err != nil {
			return nil, err
		}
		if exists {
			return nil, ErrAliasTaken
		}
		code = alias
	} else {
		generated, err := s.generateUniqueCode(ctx)
		if err != nil {
			return nil, err
		}
		code = generated
	}

	return s.urls.Create(ctx, userID, code, originalURL, expiresAt)
}

// Get returns a URL owned by the user.
func (s *URLService) Get(ctx context.Context, id, userID string) (*models.URL, error) {
	return s.urls.GetByIDForUser(ctx, id, userID)
}

// List returns all URLs owned by the user.
func (s *URLService) List(ctx context.Context, userID string) ([]*models.URL, error) {
	return s.urls.ListByUser(ctx, userID)
}

// Delete removes a URL owned by the user.
func (s *URLService) Delete(ctx context.Context, id, userID string) error {
	return s.urls.DeleteByIDForUser(ctx, id, userID)
}

// Resolve looks up a short code and records the click. Returns ErrExpired
// when the link has an expires_at in the past.
func (s *URLService) Resolve(ctx context.Context, shortCode, ip, userAgent string) (*models.URL, error) {
	u, err := s.urls.GetByShortCode(ctx, shortCode)
	if err != nil {
		if errors.Is(err, repository.ErrNotFound) {
			return nil, ErrShortNotFound
		}
		return nil, err
	}
	if u.IsExpired(time.Now()) {
		return nil, ErrExpired
	}
	// Best-effort: record click then bump counter. Errors are not fatal for
	// the redirect itself but are returned for logging by the caller.
	if err := s.clicks.Record(ctx, u.ID, ip, userAgent); err != nil {
		return u, err
	}
	if err := s.urls.IncrementClick(ctx, u.ID); err != nil {
		return u, err
	}
	return u, nil
}

func (s *URLService) generateUniqueCode(ctx context.Context) (string, error) {
	for i := 0; i < maxGenAttempts; i++ {
		code, err := GenerateShortCode(shortCodeLen)
		if err != nil {
			return "", err
		}
		exists, err := s.urls.ExistsShortCode(ctx, code)
		if err != nil {
			return "", err
		}
		if !exists {
			return code, nil
		}
	}
	return "", ErrGenFailed
}

// GenerateShortCode returns a cryptographically random code of length n drawn
// from the URL-safe shortCodeCharset.
func GenerateShortCode(n int) (string, error) {
	if n <= 0 {
		return "", errors.New("length must be positive")
	}
	buf := make([]byte, n)
	if _, err := rand.Read(buf); err != nil {
		return "", err
	}
	out := make([]byte, n)
	for i, b := range buf {
		out[i] = shortCodeCharset[int(b)%len(shortCodeCharset)]
	}
	return string(out), nil
}

// ValidateURL checks that the input parses as an http or https URL.
func ValidateURL(raw string) error {
	raw = strings.TrimSpace(raw)
	if raw == "" {
		return ErrInvalidURL
	}
	u, err := url.Parse(raw)
	if err != nil {
		return ErrInvalidURL
	}
	if u.Scheme != "http" && u.Scheme != "https" {
		return ErrInvalidURL
	}
	if u.Host == "" {
		return ErrInvalidURL
	}
	return nil
}

// ValidateAlias enforces length and charset rules for custom aliases.
func ValidateAlias(alias string) error {
	if len(alias) < minAliasLen || len(alias) > maxAliasLen {
		return ErrInvalidAlias
	}
	for _, r := range alias {
		switch {
		case r >= 'a' && r <= 'z':
		case r >= 'A' && r <= 'Z':
		case r >= '0' && r <= '9':
		case r == '-' || r == '_':
		default:
			return ErrInvalidAlias
		}
	}
	return nil
}
