package models

import (
	"testing"
	"time"
)

func TestURLIsExpired(t *testing.T) {
	now := time.Now()
	past := now.Add(-time.Hour)
	future := now.Add(time.Hour)

	cases := []struct {
		name    string
		expires *time.Time
		want    bool
	}{
		{"nil expires_at never expires", nil, false},
		{"future expires_at not expired", &future, false},
		{"past expires_at is expired", &past, true},
	}
	for _, tc := range cases {
		t.Run(tc.name, func(t *testing.T) {
			u := &URL{ExpiresAt: tc.expires}
			if got := u.IsExpired(now); got != tc.want {
				t.Errorf("IsExpired() = %v, want %v", got, tc.want)
			}
		})
	}
}
