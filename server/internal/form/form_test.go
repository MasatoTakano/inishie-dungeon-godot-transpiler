package form

import (
	"errors"
	"maps"
	"testing"
)

// 決定 1 の例（入力 → 出力）。名前にも同じ規則を当てる。
var escapeCases = []struct{ in, out string }{
	{"a b", "a%20b"},
	{"+", "%2B"},
	{"&", "%26"},
	{"=", "%3D"},
	{"%", "%25"},
	{"\n", "%0A"},
	{"\r\n", "%0D%0A"},
	{"あ", "%E3%81%82"},
	{"-._~*", "%2D%2E%5F%7E%2A"},
	{"", ""},
	{"09AZaz", "09AZaz"},
}

func TestEncodeEscapesAllButAlphanumerics(t *testing.T) {
	for _, c := range escapeCases {
		if got := Encode([]Field{{"v", c.in}}); got != "v="+c.out {
			t.Errorf("値 %q: %q、期待 %q", c.in, got, "v="+c.out)
		}
		if got := Encode([]Field{{c.in, "x"}}); got != c.out+"=x" {
			t.Errorf("名前 %q: %q、期待 %q", c.in, got, c.out+"=x")
		}
	}
}

func TestEncodeJoinsFieldsInGivenOrder(t *testing.T) {
	got := Encode([]Field{{"mode", "first"}, {"account", "1<>id<>pw"}, {"trial", ""}, {"version", "1.03501"}})
	want := "mode=first&account=1%3C%3Eid%3C%3Epw&trial=&version=1%2E03501"
	if got != want {
		t.Errorf("%q、期待 %q", got, want)
	}
}

// 決定 2 の例（入力 → 欄）。
func TestDecodeReadsFields(t *testing.T) {
	cases := []struct {
		in   string
		want map[string]string
	}{
		{"mode=first&error=", map[string]string{"mode": "first", "error": ""}},
		{"a=%E3%81%82%20b", map[string]string{"a": "あ b"}},
		{"a=%e3%81%82", map[string]string{"a": "あ"}},
		{"a=1%2B1%26%3D%25%0A", map[string]string{"a": "1+1&=%\n"}},
		{"a=b=c", map[string]string{"a": "b=c"}},
		{"a=1\n", map[string]string{"a": "1\n"}},
		{"%61%20b=1", map[string]string{"a b": "1"}},
		{"mode=first&account=1%3C%3Eid%3C%3Epw&trial=&version=1%2E03501",
			map[string]string{"mode": "first", "account": "1<>id<>pw", "trial": "", "version": "1.03501"}},
		// 並びに依らない（Flash Player の欄の並びはハッシュ表の順: 決定 1）。
		{"version=1%2E03501&trial=&account=1%3C%3Eid%3C%3Epw&mode=first",
			map[string]string{"mode": "first", "account": "1<>id<>pw", "trial": "", "version": "1.03501"}},
	}
	for _, c := range cases {
		got, err := Decode(c.in)
		if err != nil || !maps.Equal(got, c.want) {
			t.Errorf("%q: %q・%v、期待 %q", c.in, got, err, c.want)
		}
	}
}

func TestDecodeRejectsMalformedBodies(t *testing.T) {
	cases := []struct {
		in   string
		want error
	}{
		{"a=x&a=y", ErrDuplicate},
		{"a=x&%61=y", ErrDuplicate},
		{"a=1&", ErrNoEquals},
		{"a=1&&b=2", ErrNoEquals},
		{"a", ErrNoEquals},
		{"", ErrNoEquals},
		{"a=%", ErrBadPercent},
		{"a=%A", ErrBadPercent},
		{"a=%G0", ErrBadPercent},
		{"%=1", ErrBadPercent},
		{"a=%E3%81", ErrNotUTF8},
		{"a=%FF", ErrNotUTF8},
	}
	for _, c := range cases {
		got, err := Decode(c.in)
		if !errors.Is(err, c.want) || got != nil {
			t.Errorf("%q: %q・%v、期待 %v", c.in, got, err, c.want)
		}
	}
}

func TestEncodeDecodeRoundTrip(t *testing.T) {
	fields := []Field{{"mode", "first"}, {"error", "a b+c&d=e%f\ng\r\nあ-._~*"}, {"empty", ""}, {"名 前", "値"}}
	got, err := Decode(Encode(fields))
	if err != nil {
		t.Fatal(err)
	}
	want := map[string]string{}
	for _, f := range fields {
		want[f.Name] = f.Value
	}
	if !maps.Equal(got, want) {
		t.Errorf("%q、期待 %q", got, want)
	}
}
