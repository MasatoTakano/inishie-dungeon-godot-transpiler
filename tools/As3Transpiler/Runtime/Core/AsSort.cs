namespace As3Transpiler.Runtime;

// Array.sort・sortOn の並べ替え。同値の順を Flash Player と合わせるため、avmplus の QuickSort（core/ArrayClass.cpp）を移した
// Ruffle f442d833 core/src/avm2/globals/array.rs:812-893 `qsort`（「A port of the avmplus QuickSort implementation」）を、そのまま移す。
// 安定ではない。比較が同値を返す要素の順は、この手順で決まる。
internal static class AsSort
{
    public static void QuickSort<T>(Span<T> slice, Comparison<T> compare)
    {
        switch (slice.Length)
        {
            case 0 or 1:
                return;
            case 2:
                if (compare(slice[0], slice[1]) > 0) Swap(slice, 0, 1);
                return;
            case 3:
                if (compare(slice[0], slice[1]) > 0) Swap(slice, 0, 1);
                if (compare(slice[1], slice[2]) > 0)
                {
                    Swap(slice, 1, 2);
                    if (compare(slice[0], slice[1]) > 0) Swap(slice, 0, 1);
                }
                return;
        }
        // 中央の要素を軸にして、先頭へ置く。
        Swap(slice, 0, slice.Length / 2);
        int left = 0, right = slice.Length;
        while (true)
        {
            // 左から、軸より大きい要素を探す。
            do left++; while (left < slice.Length && compare(slice[left], slice[0]) <= 0);
            // 右から、軸より小さい要素を探す。
            do right--; while (right != 0 && compare(slice[right], slice[0]) >= 0);
            if (right < left) break;
            Swap(slice, left, right);
        }
        // 軸を最終の位置へ。[..right] が小さい側、[right..left] が軸と同値、[left..] が大きい側。
        Swap(slice, 0, right);
        var lower = slice[..right];
        var higher = slice[left..];
        // 小さい区画を先に並べる。
        if (lower.Length >= higher.Length)
        {
            QuickSort(higher, compare);
            QuickSort(lower, compare);
        }
        else
        {
            QuickSort(lower, compare);
            QuickSort(higher, compare);
        }
    }

    private static void Swap<T>(Span<T> slice, int a, int b) => (slice[a], slice[b]) = (slice[b], slice[a]);
}
