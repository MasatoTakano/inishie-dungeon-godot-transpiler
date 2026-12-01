namespace As3Transpiler.Runtime;

// flash.geom の参照型。AS3と同じく public Number スロット（twips量子化なし）で、値型へ分割しない。
// 定義の補助根拠: Ruffle f442d833 core/src/avm2/globals/flash/geom/{Point.as:9-12,Rectangle.as:15-20,Matrix.as:21-28,173-180,ColorTransform.as:27-45}。
// 生成器は公開メンバーを C# の名前 = AS3 の名前で引く（plan §3 の契約 2）。メソッドは原作が使うもの（Matrix の rotate・scale・translate）だけを置く。
[As3Package("flash.geom")]
public sealed class Point
{
    public double x;
    public double y;

    public Point(double x = 0, double y = 0)
    {
        this.x = x;
        this.y = y;
    }

    internal PointValue Snapshot() => new(x, y);
}

[As3Package("flash.geom")]
public sealed class Rectangle
{
    public double x;
    public double y;
    public double width;
    public double height;

    public Rectangle(double x = 0, double y = 0, double width = 0, double height = 0)
    {
        this.x = x;
        this.y = y;
        this.width = width;
        this.height = height;
    }

    internal RectangleValue Snapshot() => new(x, y, width, height);
}

[As3Package("flash.geom")]
public sealed class Matrix
{
    public double a;
    public double b;
    public double c;
    public double d;
    public double tx;
    public double ty;

    public Matrix(double a = 1, double b = 0, double c = 0, double d = 1, double tx = 0, double ty = 0)
    {
        this.a = a;
        this.b = b;
        this.c = c;
        this.d = d;
        this.tx = tx;
        this.ty = ty;
    }

    public void scale(double sx, double sy)
    {
        a *= sx;
        b *= sy;
        c *= sx;
        d *= sy;
        tx *= sx;
        ty *= sy;
    }

    // Ruffle f442d833 core/src/avm2/globals/flash/geom/Matrix.as:154-171 rotate（今の行列の左から回転を掛ける）。
    // sin・cos の最下位の桁が Flash Player と一致するかは確かめていない（.NET の Math.Sin・Math.Cos）。
    public void rotate(double angle)
    {
        double sin = Math.Sin(angle), cos = Math.Cos(angle);
        (a, b, c, d, tx, ty) = (cos * a + -sin * b, sin * a + cos * b, cos * c + -sin * d, sin * c + cos * d, cos * tx + -sin * ty, sin * tx + cos * ty);
    }

    // 同 :200-203 translate。
    public void translate(double dx, double dy)
    {
        tx += dx;
        ty += dy;
    }

    internal MatrixValue Snapshot() => new(a, b, c, d, tx, ty);
}

[As3Package("flash.geom")]
public sealed class ColorTransform
{
    public double redMultiplier;
    public double greenMultiplier;
    public double blueMultiplier;
    public double alphaMultiplier;
    public double redOffset;
    public double greenOffset;
    public double blueOffset;
    public double alphaOffset;

    public ColorTransform(double redMultiplier = 1, double greenMultiplier = 1, double blueMultiplier = 1, double alphaMultiplier = 1,
        double redOffset = 0, double greenOffset = 0, double blueOffset = 0, double alphaOffset = 0)
    {
        this.redMultiplier = redMultiplier;
        this.greenMultiplier = greenMultiplier;
        this.blueMultiplier = blueMultiplier;
        this.alphaMultiplier = alphaMultiplier;
        this.redOffset = redOffset;
        this.greenOffset = greenOffset;
        this.blueOffset = blueOffset;
        this.alphaOffset = alphaOffset;
    }

    internal ColorTransformValue Snapshot() =>
        new(redMultiplier, greenMultiplier, blueMultiplier, alphaMultiplier, redOffset, greenOffset, blueOffset, alphaOffset);
}

// 記録用の呼出し時点の値。可変な参照型を記録へ保存しないためのスナップショット。
public readonly record struct PointValue(double X, double Y);
public readonly record struct RectangleValue(double X, double Y, double Width, double Height);
public readonly record struct MatrixValue(double A, double B, double C, double D, double Tx, double Ty);
public readonly record struct ColorTransformValue(
    double RedMultiplier, double GreenMultiplier, double BlueMultiplier, double AlphaMultiplier,
    double RedOffset, double GreenOffset, double BlueOffset, double AlphaOffset);
