// Package form は、Flash のクライアント（URLVariables）と同じ規則の URL エンコードの欄を読み書きする
// （plan 2026-12-06-online-server-phase0 §1.1 の決定 1・2）。
package form

import (
	"errors"
	"net/url"
	"strings"
	"unicode/utf8"
)

// Field は欄の 1 つ。Encode は与えた順に書く。
type Field struct {
	Name  string
	Value string
}

// Decode の誤り。文に欄の名前も値も入れない（要求のログに書くので。P5）。
var (
	ErrNoEquals   = errors.New("= の無い組があります")
	ErrDuplicate  = errors.New("同じ名前の欄が 2 つ以上あります")
	ErrBadPercent = errors.New("% の形が誤っています")
	ErrNotUTF8    = errors.New("UTF-8 でない字があります")
)

// Encode は欄を本文にする: escape(名前) + "=" + escape(値) を、与えた順に & でつなぐ（決定 1。末尾に & も改行も付けない）。
func Encode(fields []Field) string {
	var b strings.Builder
	for i, f := range fields {
		if i > 0 {
			b.WriteByte('&')
		}
		escape(&b, f.Name)
		b.WriteByte('=')
		escape(&b, f.Value)
	}
	return b.String()
}

// escape は Flash の escapeMultiByte の規則: UTF-8 の各 byte のうち 0-9A-Za-z はそのまま、ほかは大文字の %XX
// （空白は %20。生の + を出さない）。
func escape(b *strings.Builder, s string) {
	const hex = "0123456789ABCDEF"
	for i := 0; i < len(s); i++ {
		c := s[i]
		if '0' <= c && c <= '9' || 'A' <= c && c <= 'Z' || 'a' <= c && c <= 'z' {
			b.WriteByte(c)
		} else {
			b.WriteByte('%')
			b.WriteByte(hex[c>>4])
			b.WriteByte(hex[c&15])
		}
	}
}

// Decode はクライアントの本文を欄にする: & で組に分け、組の最初の = の前が名前・後が値（後の = は値に残る）。
// 名前と値は %XX（大文字・小文字とも）の続きを UTF-8 として読み、ほかの字はそのまま（決定 2）。
// サーバは欄の並びに依らない。同じ名前が 2 つ以上・= の無い組（空の組を含む）・形の誤りの %・UTF-8 でない列は誤り。
func Decode(body string) (map[string]string, error) {
	fields := map[string]string{}
	for _, pair := range strings.Split(body, "&") {
		rawName, rawValue, ok := strings.Cut(pair, "=")
		if !ok {
			return nil, ErrNoEquals
		}
		name, err := unescape(rawName)
		if err != nil {
			return nil, err
		}
		value, err := unescape(rawValue)
		if err != nil {
			return nil, err
		}
		if _, dup := fields[name]; dup {
			return nil, ErrDuplicate
		}
		fields[name] = value
	}
	return fields, nil
}

// unescape は %XX を byte にし、ほかの字（+ を含む）はそのまま残す（url.PathUnescape の規則）。
func unescape(s string) (string, error) {
	u, err := url.PathUnescape(s)
	if err != nil {
		return "", ErrBadPercent
	}
	if !utf8.ValidString(u) {
		return "", ErrNotUTF8
	}
	return u, nil
}
