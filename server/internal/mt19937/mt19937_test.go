package mt19937

import (
	"slices"
	"testing"
)

// 系列の表（plan 2026-12-06-online-server-phase0 §1.6）。C# の tests/GenerationTests.cs が、同じ表を生成物の MTrandom に照らす（両側の固定）。
// getInt32 は 32 ビットを符号なしで書いた。各列は新しい生成器から。after4 は nextInt(1) を 4 回の後の nextInt(100)。
var table = []struct {
	seed    int32
	int32s  [8]uint32
	percent [8]int32 // nextInt(100)
	dice    [8]int32 // nextInt(6)
	after4  int32
}{
	{0, [8]uint32{2357136044, 2546248239, 3071714933, 3626093760, 2588848963, 3684848379, 2340255427, 3638918503}, [8]int32{54, 59, 71, 84, 60, 85, 54, 84}, [8]int32{3, 3, 4, 5, 3, 5, 3, 5}, 60},
	{1, [8]uint32{1791095845, 4282876139, 3093770124, 4005303368, 491263, 550290313, 1298508491, 4290846341}, [8]int32{41, 99, 72, 93, 0, 12, 30, 99}, [8]int32{2, 5, 4, 5, 0, 0, 1, 5}, 0},
	{5489, [8]uint32{3499211612, 581869302, 3890346734, 3586334585, 545404204, 4161255391, 3922919429, 949333985}, [8]int32{81, 13, 90, 83, 12, 96, 91, 22}, [8]int32{4, 0, 5, 5, 0, 5, 5, 1}, 12},
	{123456789, [8]uint32{2288500408, 4254805660, 2294099250, 56498137, 2188513626, 3108979485, 3064734188, 580305671}, [8]int32{53, 99, 53, 1, 50, 72, 71, 13}, [8]int32{3, 5, 3, 0, 3, 4, 4, 0}, 50},
	{2147483647, [8]uint32{1689602031, 3831148394, 2820341149, 2744746572, 370616153, 3004629480, 4141996784, 3942456616}, [8]int32{39, 89, 65, 63, 8, 69, 96, 91}, [8]int32{2, 5, 3, 3, 0, 4, 5, 5}, 8},
	{-1, [8]uint32{419326371, 479346978, 3918654476, 2416749639, 3388880820, 2260532800, 3350089942, 3309765114}, [8]int32{9, 11, 91, 56, 78, 52, 78, 77}, [8]int32{0, 0, 5, 3, 4, 3, 4, 4}, 78},
}

func TestTable(t *testing.T) {
	for _, row := range table {
		r := New(row.seed)
		var int32s [8]uint32
		for i := range int32s {
			int32s[i] = uint32(r.Int32())
		}
		if int32s != row.int32s || r.Index != 8 {
			t.Errorf("種 %d: Int32 %v・Index %d、期待 %v・8", row.seed, int32s, r.Index, row.int32s)
		}
		if got := draw(New(row.seed), 100); got != row.percent {
			t.Errorf("種 %d: NextInt(100) %v、期待 %v", row.seed, got, row.percent)
		}
		if got := draw(New(row.seed), 6); got != row.dice {
			t.Errorf("種 %d: NextInt(6) %v、期待 %v", row.seed, got, row.dice)
		}
		r = New(row.seed)
		for range 4 {
			r.NextInt(1)
		}
		if got := r.NextInt(100); got != row.after4 || r.Index != 5 {
			t.Errorf("種 %d: 4 回空回しの後の NextInt(100) %d・Index %d、期待 %d・5", row.seed, got, r.Index, row.after4)
		}
	}
}

func draw(r *Rand, n int32) (got [8]int32) {
	for i := range got {
		got[i] = r.NextInt(n)
	}
	return got
}

// Int32 は getInt32 の戻り（AS3 の ^ の値）と同じ符号つきの値（tests/GenerationTests.cs の 原作MTrandomは符号付きの先頭三値と種と消費回数を保つ）。
func TestInt32IsSigned(t *testing.T) {
	r := New(5489)
	got := []int32{r.Int32(), r.Int32(), r.Int32()}
	if want := []int32{-795755684, 581869302, -404620562}; !slices.Equal(got, want) || r.Index != 3 {
		t.Errorf("Int32 %v・Index %d、期待 %v・3", got, r.Index, want)
	}
}

// n が 0・負でも 1 回進め、積を 0 の方へ切り捨てる。NextInt2 は Number のまま（tests/GenerationTests.cs の
// 原作MTrandomの整数範囲は零と負値でも一回消費しNumberの戻りは小数を保つ と同じ値）。
func TestNextIntZeroNegativeAndNumber(t *testing.T) {
	zero := New(5489)
	if got := zero.NextInt(0); got != 0 || zero.Index != 1 {
		t.Errorf("NextInt(0) %d・Index %d、期待 0・1", got, zero.Index)
	}
	if got := zero.Int32(); got != 581869302 {
		t.Errorf("NextInt(0) の後の Int32 %d、期待 581869302", got)
	}
	if got := New(5489).NextInt(-100); got != -81 {
		t.Errorf("NextInt(-100) %d、期待 -81", got)
	}
	fraction := New(5489)
	first := float64(3499211612) // 型つきの値にして、期待値を float64 の演算（丸め）で作る
	if got, want := fraction.NextInt2(100), first/4294967296*100; got != want || fraction.Index != 1 {
		t.Errorf("NextInt2(100) %v・Index %d、期待 %v・1", got, fraction.Index, want)
	}
}
