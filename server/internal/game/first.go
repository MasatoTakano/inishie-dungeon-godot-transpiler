// Package game は、モードごとの応答の欄を作る（httpapi の振り分けの表が引く）。
package game

import (
	"crypto/rand"
	"encoding/xml"
	"errors"
	"fmt"
	"io"
	"math/big"
	"os"
	"path/filepath"
	"slices"
	"strconv"
	"strings"
	"time"

	"inishie-server/internal/form"
)

// First は first の応答（plan 2026-12-06-online-server-phase0 §1.5）を作る。欄の元は inishieFirst.xml で、起動のときに 1 回読む。
type First struct {
	fields []form.Field
	now    func() time.Time
	seed   func() int32
}

// LoadFirst は dataDir の inishieFirst.xml を読む。now は時計、seed は種の口（サーバは time.Now と Seed。テストで差し替える）。
func LoadFirst(dataDir string, now func() time.Time, seed func() int32) (*First, error) {
	file, err := os.Open(filepath.Join(dataDir, "inishieFirst.xml"))
	if err != nil {
		return nil, err
	}
	defer file.Close()
	fields, err := readFields(file)
	if err != nil {
		return nil, fmt.Errorf("%s: %w", file.Name(), err)
	}
	return &First{fields: fields, now: now, seed: seed}, nil
}

// Respond は応答の欄: ファイルの欄の time を今の時刻（1970-01-01 UTC からの秒。原作のオンライン版の server_time の意味）に替え、
// seed を足す。ほかはファイルのまま（来訪者・保存なし。疑似サーバの保存の無いときと同じ: AccessClass.as:369-377）。
func (f *First) Respond(map[string]string) []form.Field {
	fields := slices.Clone(f.fields)
	fields = set(fields, "time", strconv.FormatInt(f.now().Unix(), 10))
	return set(fields, "seed", strconv.FormatInt(int64(f.seed()), 10))
}

// set は名前の一致する欄の値を替え、無ければ末尾に足す（疑似サーバの xmlF.seed = seedAC は、E4X の要素への代入で末尾に要素を足す:
// tools/As3Transpiler/Runtime/Xml.cs の XML.SetNamed。avmplus XMLObject.cpp:723-746）。
func set(fields []form.Field, name, value string) []form.Field {
	for i := range fields {
		if fields[i].Name == name {
			fields[i].Value = value
			return fields
		}
	}
	return append(fields, form.Field{Name: name, Value: value})
}

// Seed は種: crypto/rand の 0 以上 2147483647 未満の整数（疑似サーバの seedAC = Math.floor(Math.random() × 2147483647) の範囲:
// AccessClass.as:358）。
func Seed() int32 {
	v, err := rand.Int(rand.Reader, big.NewInt(2147483647))
	if err != nil {
		panic(err) // crypto/rand.Reader の誤り（crypto/rand.Read はこのとき止まる）
	}
	return int32(v.Int64())
}

// readFields は最上位の要素（<data>）の子の要素を、並びのまま欄にする。値は、生成物の疑似サーバの経路（AccessClass.as:356-379 の
// newFirstLCFunc が new XML で読み、Main.accessEnd の受け手が String に変える）で受け取る文字列と同じにする:
//   - Runtime の E4X（tools/As3Transpiler/Runtime/Xml.cs の E4XParser.ToXml。avmplus XMLParser16.cpp）は、XML の既定の設定
//     （ignoreWhitespace が真）で、テキストの節ごとに実体を戻してから前後の空白・タブ・LF・CR（String::isSpace）を削る
//     （Unescape と Condense。_condenseWhitespace :33-45）。空白だけのテキストは節を作らない。ほかの空白（NBSP ほか）は残る。
//   - 単純な内容の要素の文字列は、テキストの節の値を連ねた物（E4XNode.ToAsString・XMLList.toString）。子の無い要素は空の文字列。
//   - encoding/xml の CharData も実体と文字の参照を戻した物なので、要素の文字を集めて同じ 4 字を削れば同じ値になる。
//
// data/inishieFirst.xml に無い形は扱わず、誤りにする: 子の要素・コメント・処理命令を持つ欄（E4X では toXMLString の書式・テキストの
// 節の区切りになる）と、同じ名前の欄（受け手は 2 件の XMLList を読む）。encoding/xml は CR LF と CR を LF にするが Runtime は
// 変えない（data は LF: .gitattributes の eol=lf）。CDATA は encoding/xml がテキストと区別しない（Runtime は未実装の印）。
func readFields(r io.Reader) ([]form.Field, error) {
	d := xml.NewDecoder(r)
	for {
		tok, err := d.Token()
		if err != nil {
			return nil, err
		}
		if _, ok := tok.(xml.StartElement); ok {
			break
		}
	}
	var fields []form.Field
	for {
		tok, err := d.Token()
		if err != nil {
			return nil, err
		}
		switch tok := tok.(type) {
		case xml.StartElement:
			name := tok.Name.Local
			if slices.ContainsFunc(fields, func(f form.Field) bool { return f.Name == name }) {
				return nil, fmt.Errorf("同じ名前の欄 %s が 2 つ以上あります", name)
			}
			value, err := text(d)
			if err != nil {
				return nil, fmt.Errorf("欄 %s: %w", name, err)
			}
			fields = append(fields, form.Field{Name: name, Value: value})
		case xml.EndElement:
			return fields, nil
		}
	}
}

// text は要素の終わりまでの文字を集め、前後の空白・タブ・LF・CR を削る。
func text(d *xml.Decoder) (string, error) {
	var b strings.Builder
	for {
		tok, err := d.Token()
		if err != nil {
			return "", err
		}
		switch tok := tok.(type) {
		case xml.CharData:
			b.Write(tok)
		case xml.EndElement:
			return strings.Trim(b.String(), " \t\n\r"), nil
		default:
			return "", errors.New("子の要素・コメント・処理命令は扱いません")
		}
	}
}
