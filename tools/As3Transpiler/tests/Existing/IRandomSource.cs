namespace InishieDungeon.Core;

// P4-b-4-b-2 Task 5: 原作 Math.random() を決定論RNGへ置換するための抽象（P11-a）。
// DrainPiece が angle/X/Y の順に3回消費する乱数源。Mt19937MapRandom が実装する。
public interface IRandomSource
{
    // [0.0, 1.0) の乱数を返す（原作 Math.random() と同じ契約）。
    double NextDouble();
}
