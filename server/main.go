// inishie-server は、イニシエダンジョンのクライアントが inishie.cgi へ送る要求に応えるサーバ（README.md）。
package main

import (
	"context"
	"log/slog"
	"net"
	"net/http"
	"os"
	"os/signal"

	"inishie-server/internal/config"
	"inishie-server/internal/httpapi"
)

func main() {
	cfg := config.Load(os.Getenv)
	log := slog.New(slog.NewJSONHandler(os.Stdout, nil))

	ln, err := net.Listen("tcp", cfg.Addr)
	if err != nil {
		log.Error("listen", "addr", cfg.Addr, "error", err.Error())
		os.Exit(1)
	}
	srv := &http.Server{Handler: httpapi.New(log, map[string]httpapi.ModeFunc{})}

	ctx, stop := signal.NotifyContext(context.Background(), os.Interrupt)
	served := make(chan error, 1)
	go func() { served <- srv.Serve(ln) }()
	log.Info("start", "addr", ln.Addr().String())

	select {
	case err := <-served:
		log.Error("serve", "error", err.Error())
		os.Exit(1)
	case <-ctx.Done():
	}
	// SIGINT で静かに止まる: 新しい要求を受けず、受けている要求を終えてから止まる。2 度目の SIGINT はすぐ止める（stop の後は既定の扱い）。
	stop()
	if err := srv.Shutdown(context.Background()); err != nil {
		log.Error("shutdown", "error", err.Error())
		os.Exit(1)
	}
	log.Info("stop")
}
