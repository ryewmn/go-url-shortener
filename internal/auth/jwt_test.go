package auth

import "testing"

func TestJWTRoundTrip(t *testing.T) {
	m := NewManager("test-secret", 1)
	token, err := m.Generate("user-1", "a@b.com")
	if err != nil {
		t.Fatalf("generate: %v", err)
	}
	claims, err := m.Parse(token)
	if err != nil {
		t.Fatalf("parse: %v", err)
	}
	if claims.UserID != "user-1" {
		t.Errorf("uid: got %q want %q", claims.UserID, "user-1")
	}
	if claims.Email != "a@b.com" {
		t.Errorf("email: got %q want %q", claims.Email, "a@b.com")
	}
}

func TestJWTRejectsBadSecret(t *testing.T) {
	m1 := NewManager("secret-one", 1)
	m2 := NewManager("secret-two", 1)
	token, err := m1.Generate("u", "e")
	if err != nil {
		t.Fatalf("generate: %v", err)
	}
	if _, err := m2.Parse(token); err == nil {
		t.Fatal("expected error parsing with wrong secret")
	}
}

func TestJWTRejectsGarbage(t *testing.T) {
	m := NewManager("s", 1)
	if _, err := m.Parse("not-a-jwt"); err == nil {
		t.Fatal("expected error on garbage token")
	}
}
