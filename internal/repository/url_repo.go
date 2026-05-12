package repository

import (
	"context"
	"database/sql"
	"errors"
	"time"

	"github.com/ryewmn/go-url-shortener/internal/models"
)

// URLRepository defines persistence operations for shortened URLs.
type URLRepository interface {
	Create(ctx context.Context, userID, shortCode, originalURL string, expiresAt *time.Time) (*models.URL, error)
	GetByShortCode(ctx context.Context, shortCode string) (*models.URL, error)
	GetByIDForUser(ctx context.Context, id, userID string) (*models.URL, error)
	ListByUser(ctx context.Context, userID string) ([]*models.URL, error)
	DeleteByIDForUser(ctx context.Context, id, userID string) error
	IncrementClick(ctx context.Context, id string) error
	ExistsShortCode(ctx context.Context, shortCode string) (bool, error)
}

// PostgresURLRepo is the Postgres-backed URLRepository.
type PostgresURLRepo struct {
	db *sql.DB
}

// NewURLRepo constructs a Postgres URL repository.
func NewURLRepo(db *sql.DB) *PostgresURLRepo {
	return &PostgresURLRepo{db: db}
}

func (r *PostgresURLRepo) Create(ctx context.Context, userID, shortCode, originalURL string, expiresAt *time.Time) (*models.URL, error) {
	const q = `INSERT INTO urls (user_id, short_code, original_url, expires_at)
	           VALUES ($1, $2, $3, $4)
	           RETURNING id, user_id, short_code, original_url, click_count, created_at, last_accessed_at, expires_at`
	u := &models.URL{}
	err := r.db.QueryRowContext(ctx, q, userID, shortCode, originalURL, expiresAt).
		Scan(&u.ID, &u.UserID, &u.ShortCode, &u.OriginalURL, &u.ClickCount, &u.CreatedAt, &u.LastAccessedAt, &u.ExpiresAt)
	if err != nil {
		return nil, err
	}
	return u, nil
}

func (r *PostgresURLRepo) GetByShortCode(ctx context.Context, shortCode string) (*models.URL, error) {
	const q = `SELECT id, user_id, short_code, original_url, click_count, created_at, last_accessed_at, expires_at
	           FROM urls WHERE short_code = $1`
	u := &models.URL{}
	err := r.db.QueryRowContext(ctx, q, shortCode).
		Scan(&u.ID, &u.UserID, &u.ShortCode, &u.OriginalURL, &u.ClickCount, &u.CreatedAt, &u.LastAccessedAt, &u.ExpiresAt)
	if errors.Is(err, sql.ErrNoRows) {
		return nil, ErrNotFound
	}
	if err != nil {
		return nil, err
	}
	return u, nil
}

func (r *PostgresURLRepo) GetByIDForUser(ctx context.Context, id, userID string) (*models.URL, error) {
	const q = `SELECT id, user_id, short_code, original_url, click_count, created_at, last_accessed_at, expires_at
	           FROM urls WHERE id = $1 AND user_id = $2`
	u := &models.URL{}
	err := r.db.QueryRowContext(ctx, q, id, userID).
		Scan(&u.ID, &u.UserID, &u.ShortCode, &u.OriginalURL, &u.ClickCount, &u.CreatedAt, &u.LastAccessedAt, &u.ExpiresAt)
	if errors.Is(err, sql.ErrNoRows) {
		return nil, ErrNotFound
	}
	if err != nil {
		return nil, err
	}
	return u, nil
}

func (r *PostgresURLRepo) ListByUser(ctx context.Context, userID string) ([]*models.URL, error) {
	const q = `SELECT id, user_id, short_code, original_url, click_count, created_at, last_accessed_at, expires_at
	           FROM urls WHERE user_id = $1 ORDER BY created_at DESC`
	rows, err := r.db.QueryContext(ctx, q, userID)
	if err != nil {
		return nil, err
	}
	defer rows.Close()

	var out []*models.URL
	for rows.Next() {
		u := &models.URL{}
		if err := rows.Scan(&u.ID, &u.UserID, &u.ShortCode, &u.OriginalURL, &u.ClickCount, &u.CreatedAt, &u.LastAccessedAt, &u.ExpiresAt); err != nil {
			return nil, err
		}
		out = append(out, u)
	}
	return out, rows.Err()
}

func (r *PostgresURLRepo) DeleteByIDForUser(ctx context.Context, id, userID string) error {
	const q = `DELETE FROM urls WHERE id = $1 AND user_id = $2`
	res, err := r.db.ExecContext(ctx, q, id, userID)
	if err != nil {
		return err
	}
	n, err := res.RowsAffected()
	if err != nil {
		return err
	}
	if n == 0 {
		return ErrNotFound
	}
	return nil
}

func (r *PostgresURLRepo) IncrementClick(ctx context.Context, id string) error {
	const q = `UPDATE urls SET click_count = click_count + 1, last_accessed_at = NOW() WHERE id = $1`
	_, err := r.db.ExecContext(ctx, q, id)
	return err
}

func (r *PostgresURLRepo) ExistsShortCode(ctx context.Context, shortCode string) (bool, error) {
	const q = `SELECT 1 FROM urls WHERE short_code = $1 LIMIT 1`
	var x int
	err := r.db.QueryRowContext(ctx, q, shortCode).Scan(&x)
	if errors.Is(err, sql.ErrNoRows) {
		return false, nil
	}
	if err != nil {
		return false, err
	}
	return true, nil
}
