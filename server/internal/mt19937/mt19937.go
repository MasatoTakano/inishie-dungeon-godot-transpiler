// Package mt19937 は、原作のクライアントの MTrandom（ffdec_export/script/scripts/MTrandom.as:20-118）と同じ系列を作る
// MT19937（plan 2026-12-06-online-server-phase0 §1.6）。サーバが、クライアントと同じ種から同じ乱数を引くために使う。
package mt19937

const (
	n         = 624        // MT_N（MTrandom.as:8）
	m         = 397        // MT_M（:10）
	matrixA   = 0x9908B0DF // MATRIX_A（:12）
	upperMask = 0x80000000 // UPPER_MASK（:14）
	lowerMask = 0x7FFFFFFF // LOWER_MASK（:16）
)

// Rand は 1 つの系列。
type Rand struct {
	// Index は引いた回数（MTrandom の index。uint で、getInt32 ごとに 1 足す: :22・:69）。
	Index uint32
	mt    [n]uint32
	mti   int
}

// New は種 seed の系列を作る（:26-62）。mt[0] は種の 32 ビット（負の種はビットのまま: :46 の & と Vector.<uint> への格納）、
// 続きは mt[i] = 1812433253 × (mt[i-1] ^ mt[i-1] >>> 30) + i の下位 32 ビット（:48-61。16 ビットに分けた掛け算は、32 ビットの剰余と同じ値）。
func New(seed int32) *Rand {
	r := &Rand{}
	r.mt[0] = uint32(seed)
	for i := 1; i < n; i++ {
		r.mt[i] = 1812433253*(r.mt[i-1]^r.mt[i-1]>>30) + uint32(i)
	}
	r.mti = n
	return r
}

// Int32 は getInt32（:64-98）: Index を 1 足し、624 個を使い切っていれば作り直し（:70-92。標準の MT19937）、tempering した値を返す
// （:93-97）。戻りは AS3 の ^ の値（ToInt32）なので、32 ビットを符号つきで読んだ値。
// 原作の :72-75（mti が N+1 なら種 5489 で初期化）は、構築が必ず初期化して mti を N にするので通らない。
func (r *Rand) Int32() int32 {
	r.Index++
	if r.mti >= n {
		var i int
		for ; i < n-m; i++ {
			r.mt[i] = r.mt[i+m] ^ twist(r.mt[i], r.mt[i+1])
		}
		for ; i < n-1; i++ {
			r.mt[i] = r.mt[i+(m-n)] ^ twist(r.mt[i], r.mt[i+1])
		}
		r.mt[n-1] = r.mt[m-1] ^ twist(r.mt[n-1], r.mt[0])
		r.mti = 0
	}
	y := r.mt[r.mti]
	r.mti++
	y ^= y >> 11
	y ^= y << 7 & 0x9D2C5680
	y ^= y << 15 & 0xEFC60000
	y ^= y >> 18
	return int32(y)
}

// twist は、上位 1 ビットの upper と下位 31 ビットの lower を合わせた値の >>> 1 と、奇数なら MATRIX_A の ^（:79-80 ほか）。
func twist(upper, lower uint32) uint32 {
	y := upper&upperMask | lower&lowerMask
	return y>>1 ^ y&1*matrixA
}

// NextInt は nextInt（:100-108）: NextInt2 と同じ積を、戻りの型 int へ変える（ToInt32。積は (-2^31, 2^31) の有限の値なので、
// 0 の方への切り捨て）。n が 0・負でも 1 回進め、負の n は 0 以下の値になる。
func (r *Rand) NextInt(n int32) int32 {
	return int32(r.NextInt2(n))
}

// NextInt2 は nextInt2（:110-118）: getInt32() × 2^-32 に、負なら 1 を足し（どちらも double で丸めずに表せる）、n を掛けた Number
// （この積は double の丸めを受ける）。
func (r *Rand) NextInt2(n int32) float64 {
	x := float64(r.Int32()) * (1.0 / 4294967296)
	if x < 0 {
		x += 1
	}
	return x * float64(n)
}
