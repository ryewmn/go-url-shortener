package service

import (
	"strings"
	"testing"
)

func TestGenerateShortCodeLength(t *testing.T) {
	for _, n := range []int{1, 7, 16, 32} {
		c, err := GenerateShortCode(n)
		if err != nil {
			t.Fatalf("len=%d: %v", n, err)
		}
		if len(c) != n {
			t.Errorf("len=%d: got %d (%q)", n, len(c), c)
		}
	}
}

func TestGenerateShortCodeCharset(t *testing.T) {
	c, err := GenerateShortCode(128)
	if err != nil {
		t.Fatalf("gen: %v", err)
	}
	for _, r := range c {
		if !strings.ContainsRune(shortCodeCharset, r) {
			t.Fatalf("char %q not in charset", r)
		}
	}
}

func TestGenerateShortCodeRejectsBadLen(t *testing.T) {
	if _, err := GenerateShortCode(0); err == nil {
		t.Fatal("expected error for len=0")
	}
	if _, err := GenerateShortCode(-1); err == nil {
		t.Fatal("expected error for negative len")
	}
}

func TestGenerateShortCodeNonDeterministic(t *testing.T) {
	a, _ := GenerateShortCode(10)
	b, _ := GenerateShortCode(10)
	if a == b {
		t.Fatalf("expected different codes (got %q twice)", a)
	}
}

func TestValidateURL(t *testing.T) {
	good := []string{
		"http://example.com",
		"https://example.com/path?q=1",
		"https://sub.example.com:8080/x",
	}
	for _, u := range good {
		if err := ValidateURL(u); err != nil {
			t.Errorf("good %q: %v", u, err)
		}
	}

	bad := []string{
		"",
		"   ",
		"ftp://example.com",
		"javascript:alert(1)",
		"example.com",
		"http://",
	}
	for _, u := range bad {
		if err := ValidateURL(u); err == nil {
			t.Errorf("bad %q: expected error", u)
		}
	}
}

func TestValidateAlias(t *testing.T) {
	good := []string{"abc", "my-link_42", "ABCdef123"}
	for _, a := range good {
		if err := ValidateAlias(a); err != nil {
			t.Errorf("good %q: %v", a, err)
		}
	}
	bad := []string{"", "ab", strings.Repeat("a", 33), "has space", "has/slash", "emoji\U0001F600", "dot.alias"}
	for _, a := range bad {
		if err := ValidateAlias(a); err == nil {
			t.Errorf("bad %q: expected error", a)
		}
	}
}
