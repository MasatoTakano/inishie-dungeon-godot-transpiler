// Package httpapi は、サーバの HTTP の口（GET /health・POST /inishie.cgi）と要求のログ（P5）を持つ。
package httpapi

import (
	"errors"
	"io"
	"log/slog"
	"maps"
	"net/http"
	"slices"
	"time"

	"inishie-server/internal/form"
)

// Version はクライアントの版（要求の version と同じ）。/health が返す。
const Version = "1.03501"

// ModeFunc は 1 つのモードの応答を作る。fields は decode した要求の欄。戻りは応答の欄（mode を含む）で、並びのまま encode する。
type ModeFunc func(fields map[string]string) []form.Field

// New は口を作る。log は要求ごとに 1 行を書く先。modes は mode の名前から応答を作る関数を引く表（表に無い mode は未対応の error）。
func New(log *slog.Logger, modes map[string]ModeFunc) http.Handler {
	return &server{log: log, modes: modes}
}

type server struct {
	log   *slog.Logger
	modes map[string]ModeFunc
}

var (
	errNotPost = errors.New("POST でありません")
	errNoMode  = errors.New("mode がありません")
)

// ServeHTTP は要求を振り分け、要求ごとに 1 行のログを書く。書くのは mode・欄の名前・状態・時間（と口・誤り）で、欄の値は書かない（P5。account は passCode を持つ）。
func (s *server) ServeHTTP(w http.ResponseWriter, r *http.Request) {
	start := time.Now()
	status, attrs := s.route(w, r)
	attrs = append([]slog.Attr{
		slog.String("method", r.Method),
		slog.String("path", r.URL.Path),
		slog.Int("status", status),
		slog.Float64("duration_ms", float64(time.Since(start))/float64(time.Millisecond)),
	}, attrs...)
	s.log.LogAttrs(r.Context(), slog.LevelInfo, "request", attrs...)
}

func (s *server) route(w http.ResponseWriter, r *http.Request) (int, []slog.Attr) {
	switch {
	case r.URL.Path == "/health" && r.Method == http.MethodGet:
		w.Header().Set("Content-Type", "application/json")
		io.WriteString(w, `{"status":"ok","version":"`+Version+`"}`)
		return http.StatusOK, nil
	case r.URL.Path == "/inishie.cgi":
		return s.cgi(w, r)
	default:
		http.NotFound(w, r)
		return http.StatusNotFound, nil
	}
}

// cgi は本文を decode し、mode で振り分けて、応答の欄を encode して返す（状態 200）。
// POST でない・本文が decode できない・mode が無いは 400（クライアントは ioError の経路）。
func (s *server) cgi(w http.ResponseWriter, r *http.Request) (int, []slog.Attr) {
	if r.Method != http.MethodPost {
		return badRequest(w, errNotPost)
	}
	body, err := io.ReadAll(r.Body)
	if err != nil {
		return badRequest(w, err)
	}
	fields, err := form.Decode(string(body))
	if err != nil {
		return badRequest(w, err)
	}
	attrs := []slog.Attr{slog.Any("fields", slices.Sorted(maps.Keys(fields)))}
	mode, ok := fields["mode"]
	if !ok {
		return badRequest(w, errNoMode, attrs...)
	}
	attrs = append([]slog.Attr{slog.String("mode", mode)}, attrs...)
	respond := s.modes[mode]
	if respond == nil {
		respond = unhandled
	}
	w.Header().Set("Content-Type", "application/x-www-form-urlencoded")
	io.WriteString(w, form.Encode(respond(fields)))
	return http.StatusOK, attrs
}

// unhandled は表に無いモードの応答。Main.accessError は error に「なおしてください」があるとエラーの画面で止まる（P4）。
func unhandled(fields map[string]string) []form.Field {
	mode := fields["mode"]
	return []form.Field{{Name: "mode", Value: mode}, {Name: "error", Value: mode + " は まだ サーバで あつかえません。なおしてください"}}
}

func badRequest(w http.ResponseWriter, err error, attrs ...slog.Attr) (int, []slog.Attr) {
	http.Error(w, err.Error(), http.StatusBadRequest)
	return http.StatusBadRequest, append(attrs, slog.String("error", err.Error()))
}
