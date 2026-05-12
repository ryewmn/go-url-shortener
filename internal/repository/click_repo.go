package repository

import (
	"context"
	"database/sql"
)

// ClickRepository defines persistence operations for click events.
type ClickRepository interface {
	Record(ctx context.Context, urlID, ip, userAgent string) error
}

// PostgresClickRepo is the Postgres-backed ClickRepository.
type PostgresClickRepo struct {
	db *sql.DB
}

// NewClickRepo constructs a Postgres click event repository.
func NewClickRepo(db *sql.DB) *PostgresClickRepo {
	return &PostgresClickRepo{db: db}
}

func (r *PostgresClickRepo) Record(ctx context.Context, urlID, ip, userAgent string) error {
	const q = `INSERT INTO click_events (url_id, ip, user_agent) VALUES ($1, $2, $3)`
	_, err := r.db.ExecContext(ctx, q, urlID, ip, userAgent)
	return err
}
