package config

import "testing"

func TestLoadDefaults(t *testing.T) {
	got := Load(func(string) string { return "" })
	want := Config{Addr: "127.0.0.1:8080", DataDir: "../data"}
	if got != want {
		t.Errorf("%+v、期待 %+v", got, want)
	}
}

func TestLoadReadsEnvironment(t *testing.T) {
	env := map[string]string{"INISHIE_ADDR": "0.0.0.0:9000", "INISHIE_DATA": `C:\data`}
	got := Load(func(name string) string { return env[name] })
	want := Config{Addr: "0.0.0.0:9000", DataDir: `C:\data`}
	if got != want {
		t.Errorf("%+v、期待 %+v", got, want)
	}
}
