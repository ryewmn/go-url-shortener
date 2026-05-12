package api

import (
	"time"

	"github.com/gin-gonic/gin"
	"github.com/redis/go-redis/v9"

	"github.com/ryewmn/go-url-shortener/internal/auth"
	"github.com/ryewmn/go-url-shortener/internal/middleware"
)

// RouterDeps bundles dependencies required to build the HTTP router.
type RouterDeps struct {
	Auth   *AuthHandler
	URL    *URLHandler
	Health *HealthHandler
	JWT    *auth.Manager
	Redis  *redis.Client
}

// NewRouter wires all routes and middleware and returns the Gin engine.
func NewRouter(d RouterDeps) *gin.Engine {
	r := gin.New()
	r.Use(gin.Recovery(), gin.Logger())

	r.GET("/health", d.Health.Check)

	authGroup := r.Group("/auth")
	{
		authGroup.POST("/signup", d.Auth.Signup)
		authGroup.POST("/login", d.Auth.Login)
	}

	urls := r.Group("/urls")
	urls.Use(middleware.Auth(d.JWT))
	{
		urls.POST("", d.URL.Create)
		urls.GET("", d.URL.List)
		urls.GET("/:id", d.URL.Get)
		urls.DELETE("/:id", d.URL.Delete)
	}

	// Public redirect. Rate-limited per IP via Redis fixed window.
	r.GET("/:shortCode", middleware.RateLimit(d.Redis, 100, 10*time.Second), d.URL.Redirect)

	return r
}
