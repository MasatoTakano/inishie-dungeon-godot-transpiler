// Package config は、サーバの設定を環境変数から読む。
package config

// Config はサーバの設定。
type Config struct {
	Addr    string // INISHIE_ADDR: 待ち受けの場所
	DataDir string // INISHIE_DATA: data/*.xml の場所（first が読む）
}

// Load は環境変数（getenv が引く）から設定を読む。空の変数は既定にする。
func Load(getenv func(string) string) Config {
	return Config{
		Addr:    orDefault(getenv("INISHIE_ADDR"), "127.0.0.1:8080"),
		DataDir: orDefault(getenv("INISHIE_DATA"), "../data"),
	}
}

func orDefault(value, fallback string) string {
	if value == "" {
		return fallback
	}
	return value
}
