package game

import (
	"os"
	"path/filepath"
	"slices"
	"strings"
	"testing"
	"time"

	"inishie-server/internal/form"
)

// 時計と種の口に入れる固定の値。
var (
	fixedNow  = func() time.Time { return time.Unix(1765000000, 999_000_000).In(time.FixedZone("JST", 9*3600)) }
	fixedSeed = func() int32 { return 2147483646 }
)

// リポジトリの data/inishieFirst.xml の <data> の子の要素の名前（並びのまま）。
var dataFileNames = []string{
	"mode", "time", "playcount", "counttime", "regularflag", "registflag", "loginkey", "upresettime",
	"chalist", "enelist", "droplist", "itemlist", "floorname", "talkdata", "skilldata", "challengedata",
	"ezukan", "izukan", "questData", "charaData", "partyData", "itemData", "mydata",
}

func names(fields []form.Field) []string {
	var got []string
	for _, f := range fields {
		got = append(got, f.Name)
	}
	return got
}

func value(fields []form.Field, name string) string {
	for _, f := range fields {
		if f.Name == name {
			return f.Value
		}
	}
	return "<無い>"
}

// 欄はファイルの <data> の子の要素を並びのまま全部、seed は末尾に足す。time は今の時刻の秒・seed は種の口の値。ほかはファイルのまま。
func TestFirstFromDataFile(t *testing.T) {
	first, err := LoadFirst(filepath.Join("..", "..", "..", "data"), fixedNow, fixedSeed)
	if err != nil {
		t.Fatal(err)
	}
	got := first.Respond(map[string]string{"mode": "first", "account": "1<>id<>pw", "trial": "", "version": "1.03501"})
	if want := append(slices.Clone(dataFileNames), "seed"); !slices.Equal(names(got), want) {
		t.Fatalf("欄の名前 %q、期待 %q", names(got), want)
	}
	for name, want := range map[string]string{
		"mode": "first", "time": "1765000000", "seed": "2147483646",
		"playcount": "200", "counttime": "0", "regularflag": "1", "registflag": "", "loginkey": "testLK", "questData": "", "mydata": "",
	} {
		if v := value(got, name); v != want {
			t.Errorf("%s %q、期待 %q", name, v, want)
		}
	}
	// 複数の行の欄: 前後の空白・改行は削られ、中の改行は残る。実体は戻る。
	for _, name := range []string{"chalist", "enelist", "droplist", "itemlist", "floorname", "talkdata", "skilldata", "challengedata"} {
		v := value(got, name)
		if v == "" || strings.Trim(v, " \t\n\r") != v || !strings.Contains(v, "\n") || strings.Contains(v, "&lt;") {
			t.Errorf("%s の値の形（先頭 %q・末尾 %q）", name, head(v), tail(v))
		}
	}
	if !strings.Contains(value(got, "talkdata"), "<") {
		t.Errorf("talkdata の &lt; が < に戻っていない")
	}
}

func head(s string) string { return s[:min(len(s), 20)] }
func tail(s string) string { return s[max(0, len(s)-20):] }

// 値は、Runtime の E4X（tools/As3Transpiler/Runtime/Xml.cs）で要素を文字列にした物と同じ: 実体を戻してから、前後の
// 空白・タブ・LF・CR だけを削る（ほかの空白〔NBSP〕は残す）。空の要素・中身の無い要素は空の文字列。
func TestFirstValueWhitespace(t *testing.T) {
	dir := t.TempDir()
	xml := "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<data>\n" +
		"  <mode>first</mode>\n" +
		"  <pad> \t a  b \t </pad>\n" +
		"  <lines>\n1/x/\n  2/y/\n    </lines>\n" +
		"  <entity> &lt;a:0,b:&gt; &amp; </entity>\n" +
		"  <refspace>&#32;&#10;x&#9;&#13;</refspace>\n" +
		"  <nbsp>&#160;x&#160;</nbsp>\n" +
		"  <empty></empty>\n" +
		"  <closed/>\n" +
		"  <blank>  \n  </blank>\n" +
		"  <time>86400</time>\n" +
		"</data>\n"
	if err := os.WriteFile(filepath.Join(dir, "inishieFirst.xml"), []byte(xml), 0o644); err != nil {
		t.Fatal(err)
	}
	first, err := LoadFirst(dir, fixedNow, fixedSeed)
	if err != nil {
		t.Fatal(err)
	}
	want := []form.Field{
		{Name: "mode", Value: "first"},
		{Name: "pad", Value: "a  b"},
		{Name: "lines", Value: "1/x/\n  2/y/"},
		{Name: "entity", Value: "<a:0,b:> &"},
		{Name: "refspace", Value: "x"},
		{Name: "nbsp", Value: " x "},
		{Name: "empty", Value: ""},
		{Name: "closed", Value: ""},
		{Name: "blank", Value: ""},
		{Name: "time", Value: "1765000000"},
		{Name: "seed", Value: "2147483646"},
	}
	if got := first.Respond(map[string]string{"mode": "first"}); !slices.Equal(got, want) {
		t.Errorf("欄 %q、期待 %q", got, want)
	}
}

// 応答ごとに時計と種の口を引き、前の応答の欄を変えない。
func TestFirstRespondsWithCurrentClockAndSeed(t *testing.T) {
	now := time.Unix(100, 0)
	seed := int32(0)
	first, err := LoadFirst(filepath.Join("..", "..", "..", "data"), func() time.Time { return now }, func() int32 { return seed })
	if err != nil {
		t.Fatal(err)
	}
	a := first.Respond(nil)
	now, seed = time.Unix(200, 0), 7
	b := first.Respond(nil)
	if value(a, "time") != "100" || value(a, "seed") != "0" || value(b, "time") != "200" || value(b, "seed") != "7" {
		t.Errorf("1 回目 time %q・seed %q、2 回目 time %q・seed %q", value(a, "time"), value(a, "seed"), value(b, "time"), value(b, "seed"))
	}
}

// ファイルが無ければ読込みの誤り（起動で止まる）。
func TestLoadFirstMissingFile(t *testing.T) {
	if _, err := LoadFirst(t.TempDir(), fixedNow, fixedSeed); err == nil {
		t.Error("ファイルが無いのに誤りにならない")
	}
}

// 種は 0 以上 2147483647 未満（疑似サーバの種〔AccessClass.as:358〕と同じ範囲）。
func TestSeedRange(t *testing.T) {
	if s := Seed(); s < 0 || s == 2147483647 {
		t.Errorf("種 %d", s)
	}
}
