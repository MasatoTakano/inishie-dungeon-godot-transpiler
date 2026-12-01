namespace As3Transpiler.Runtime;

// 環境が発生順に保持する記録。ホストは派生レコード（SE要求・フラグ書込み等）を同じ列へ追加できる。
public abstract record FlashRecord;

public sealed record CursorWrite(string Cursor) : FlashRecord;

// 描画要求。画像は BitmapData.Id、引数は呼出し時点のスナップショットで保持する（画素内容は指紋・格納値で照合）。
public sealed record FillRectCall(int Target, RectangleValue Rect, uint Color) : FlashRecord;

public sealed record CopyPixelsCall(int Target, int Source, RectangleValue SourceRect, PointValue DestPoint,
    int? AlphaBitmap, PointValue? AlphaPoint, bool MergeAlpha) : FlashRecord;

public sealed record DrawCall(int Target, int Source, MatrixValue? Matrix, ColorTransformValue? ColorTransform,
    string? BlendMode, RectangleValue? ClipRect, bool Smoothing) : FlashRecord;
