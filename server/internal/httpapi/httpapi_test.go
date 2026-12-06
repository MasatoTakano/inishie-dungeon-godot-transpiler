package httpapi

import (
	"bytes"
	"encoding/json"
	"log/slog"
	"maps"
	"net/http"
	"net/http/httptest"
	"slices"
	"strings"
	"testing"

	"inishie-server/internal/form"
)

// serve は 1 つの要求を口へ通し、応答と要求のログを返す。
func serve(modes map[string]ModeFunc, method, path, body string) (*httptest.ResponseRecorder, string) {
	var log bytes.Buffer
	h := New(slog.New(slog.NewJSONHandler(&log, nil)), modes)
	req := httptest.NewRequest(method, path, strings.NewReader(body))
	req.Header.Set("Content-Type", "application/x-www-form-urlencoded")
	rec := httptest.NewRecorder()
	h.ServeHTTP(rec, req)
	return rec, log.String()
}

func TestHealth(t *testing.T) {
	rec, _ := serve(nil, http.MethodGet, "/health", "")
	if rec.Code != http.StatusOK || rec.Header().Get("Content-Type") != "application/json" {
		t.Fatalf("状態 %d・Content-Type %q", rec.Code, rec.Header().Get("Content-Type"))
	}
	if got := rec.Body.String(); got != `{"status":"ok","version":"1.03501"}` {
		t.Errorf("本文 %q", got)
	}
}

func TestUnhandledModeReturnsErrorField(t *testing.T) {
	for _, mode := range []string{"datasave", "あ b+&="} {
		body := form.Encode([]form.Field{{Name: "mode", Value: mode}, {Name: "account", Value: "1<>id<>pw"}, {Name: "trial"}, {Name: "version", Value: "1.03501"}})
		rec, _ := serve(map[string]ModeFunc{}, http.MethodPost, "/inishie.cgi", body)
		if rec.Code != http.StatusOK || rec.Header().Get("Content-Type") != "application/x-www-form-urlencoded" {
			t.Fatalf("%q: 状態 %d・Content-Type %q", mode, rec.Code, rec.Header().Get("Content-Type"))
		}
		// クライアントの decode（決定 2）で読める。error は Main.accessError の「なおしてください」でエラーの画面へ行く文。
		got, err := form.Decode(rec.Body.String())
		want := map[string]string{"mode": mode, "error": mode + " は まだ サーバで あつかえません。なおしてください"}
		if err != nil || !maps.Equal(got, want) {
			t.Errorf("%q: 本文 %q → %q・%v、期待 %q", mode, rec.Body.String(), got, err, want)
		}
	}
}

func TestRegisteredModeIsDispatched(t *testing.T) {
	modes := map[string]ModeFunc{"first": func(fields map[string]string) []form.Field {
		return []form.Field{{Name: "mode", Value: "first"}, {Name: "got", Value: fields["account"]}}
	}}
	rec, _ := serve(modes, http.MethodPost, "/inishie.cgi", "account=1%3C%3Eid%3C%3Epw&mode=first&trial=&version=1%2E03501")
	if rec.Code != http.StatusOK {
		t.Fatalf("状態 %d", rec.Code)
	}
	if got := rec.Body.String(); got != "mode=first&got=1%3C%3Eid%3C%3Epw" {
		t.Errorf("本文 %q", got)
	}
}

func TestBadRequests(t *testing.T) {
	cases := []struct{ name, method, body string }{
		{"POST でない", http.MethodGet, "mode=first"},
		{"mode が無い", http.MethodPost, "trial=&version=1%2E03501"},
		{"= の無い組", http.MethodPost, "mode=first&trial"},
		{"同じ名前", http.MethodPost, "mode=first&mode=first"},
		{"形の誤りの %", http.MethodPost, "mode=%G0"},
	}
	for _, c := range cases {
		rec, _ := serve(map[string]ModeFunc{}, c.method, "/inishie.cgi", c.body)
		if rec.Code != http.StatusBadRequest {
			t.Errorf("%s: 状態 %d", c.name, rec.Code)
		}
	}
}

// 要求のログに欄の値を書かない（account は passCode を持つ。P5）。
func TestRequestLogHasNoValues(t *testing.T) {
	account := form.Encode([]form.Field{{Name: "account", Value: "1<>secretid<>secretpass"}})
	cases := []struct {
		body   string
		status float64
		mode   any
		fields []any
	}{
		{"mode=datasave&" + account + "&trial=&version=1%2E03501", 200, "datasave", []any{"account", "mode", "trial", "version"}},
		{"mode=datasave&" + account + "&trial", 400, nil, nil},
	}
	for _, c := range cases {
		_, log := serve(map[string]ModeFunc{}, http.MethodPost, "/inishie.cgi", c.body)
		if strings.Contains(log, "secret") || strings.Count(log, "\n") != 1 {
			t.Fatalf("ログ %q", log)
		}
		var line map[string]any
		if err := json.Unmarshal([]byte(log), &line); err != nil {
			t.Fatal(err)
		}
		fields, _ := line["fields"].([]any)
		if line["status"] != c.status || line["mode"] != c.mode || !slices.Equal(fields, c.fields) || line["duration_ms"] == nil {
			t.Errorf("ログ %q", log)
		}
	}
}
