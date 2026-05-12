package main

import (
	"context"
	"errors"
	"log"
	"net/http"
	"os"
	"os/signal"
	"syscall"
	"time"

	"github.com/redis/go-redis/v9"

	"github.com/ryewmn/go-url-shortener/internal/api"
	"github.com/ryewmn/go-url-shortener/internal/auth"
	"github.com/ryewmn/go-url-shortener/internal/config"
	"github.com/ryewmn/go-url-shortener/internal/database"
	"github.com/ryewmn/go-url-shortener/internal/repository"
	"github.com/ryewmn/go-url-shortener/internal/service"
)

func main() {
	cfg, err := config.Load()
	if err != nil {
		log.Fatalf("config: %v", err)
	}

	db, err := database.Open(cfg.DatabaseURL)
	if err != nil {
		log.Fatalf("database: %v", err)
	}
	defer db.Close()

	if dir := os.Getenv("MIGRATIONS_DIR"); dir != "" {
		if err := database.RunMigrations(db, dir); err != nil {
			log.Fatalf("migrations: %v", err)
		}
	}

	redisOpts, err := redis.ParseURL(cfg.RedisURL)
	if err != nil {
		log.Fatalf("redis url: %v", err)
	}
	rdb := redis.NewClient(redisOpts)
	defer rdb.Close()

	jwt := auth.NewManager(cfg.JWTSecret, cfg.JWTExpiryHours)

	userRepo := repository.NewUserRepo(db)
	urlRepo := repository.NewURLRepo(db)
	clickRepo := repository.NewClickRepo(db)

	authSvc := service.NewAuthService(userRepo, jwt)
	urlSvc := service.NewURLService(urlRepo, clickRepo)

	router := api.NewRouter(api.RouterDeps{
		Auth:   api.NewAuthHandler(authSvc),
		URL:    api.NewURLHandler(urlSvc, rdb, cfg.BaseURL),
		Health: api.NewHealthHandler(db),
		JWT:    jwt,
		Redis:  rdb,
	})

	srv := &http.Server{
		Addr:              ":" + cfg.Port,
		Handler:           router,
		ReadHeaderTimeout: 5 * time.Second,
	}

	go func() {
		log.Printf("listening on :%s", cfg.Port)
		if err := srv.ListenAndServe(); err != nil && !errors.Is(err, http.ErrServerClosed) {
			log.Fatalf("server: %v", err)
		}
	}()

	stop := make(chan os.Signal, 1)
	signal.Notify(stop, syscall.SIGINT, syscall.SIGTERM)
	<-stop

	log.Println("shutting down")
	ctx, cancel := context.WithTimeout(context.Background(), 10*time.Second)
	defer cancel()
	if err := srv.Shutdown(ctx); err != nil {
		log.Printf("shutdown: %v", err)
	}
}
