package service

import (
	"context"
	"errors"
	"strings"

	"github.com/ryewmn/go-url-shortener/internal/auth"
	"github.com/ryewmn/go-url-shortener/internal/repository"
)

// Common authentication errors.
var (
	ErrEmailTaken         = errors.New("email already registered")
	ErrInvalidCredentials = errors.New("invalid credentials")
	ErrInvalidInput       = errors.New("invalid input")
)

// AuthService handles signup and login.
type AuthService struct {
	users repository.UserRepository
	jwt   *auth.Manager
}

// NewAuthService constructs an AuthService.
func NewAuthService(users repository.UserRepository, jwt *auth.Manager) *AuthService {
	return &AuthService{users: users, jwt: jwt}
}

// Signup registers a new user and returns the created user along with a JWT.
func (s *AuthService) Signup(ctx context.Context, email, password string) (string, error) {
	email = strings.ToLower(strings.TrimSpace(email))
	if email == "" || !strings.Contains(email, "@") {
		return "", ErrInvalidInput
	}
	if len(password) < 8 {
		return "", ErrInvalidInput
	}

	if existing, err := s.users.GetByEmail(ctx, email); err == nil && existing != nil {
		return "", ErrEmailTaken
	} else if err != nil && !errors.Is(err, repository.ErrNotFound) {
		return "", err
	}

	hash, err := auth.HashPassword(password)
	if err != nil {
		return "", err
	}
	u, err := s.users.Create(ctx, email, hash)
	if err != nil {
		return "", err
	}
	return s.jwt.Generate(u.ID, u.Email)
}

// Login validates credentials and returns a JWT on success.
func (s *AuthService) Login(ctx context.Context, email, password string) (string, error) {
	email = strings.ToLower(strings.TrimSpace(email))
	u, err := s.users.GetByEmail(ctx, email)
	if err != nil {
		if errors.Is(err, repository.ErrNotFound) {
			return "", ErrInvalidCredentials
		}
		return "", err
	}
	if !auth.CheckPassword(u.PasswordHash, password) {
		return "", ErrInvalidCredentials
	}
	return s.jwt.Generate(u.ID, u.Email)
}
