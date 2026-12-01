using As3Transpiler.Runtime;
using Xunit;

namespace As3Transpiler.Tests;

// flash.geom の参照型。既定値は AIR 仕様の引数既定、Matrix.scale は a*=sx,b*=sy,c*=sx,d*=sy,tx*=sx,ty*=sy。
public sealed class GeometryTests
{
    [Fact]
    public void PointとRectangleは参照共有しNumberを量子化しない()
    {
        var point = new Point();
        Assert.Equal((0d, 0d), (point.x, point.y));
        var alias = point;
        alias.x = 1.26;
        Assert.Equal(1.26, point.x);

        var rect = new Rectangle();
        Assert.Equal((0d, 0d, 0d, 0d), (rect.x, rect.y, rect.width, rect.height));
        rect = new Rectangle(264, 240.5, 27, -0.04);
        var shared = rect;
        shared.width = 27.9;
        Assert.Equal((264d, 240.5, 27.9, -0.04), (rect.x, rect.y, rect.width, rect.height));
        Assert.Equal((-1.26, 3d), (new Point(-1.26, 3).x, new Point(-1.26, 3).y));
    }

    [Fact]
    public void Matrixは恒等既定でscaleが全成分へ掛かる()
    {
        var identity = new Matrix();
        Assert.Equal((1d, 0d, 0d, 1d, 0d, 0d), (identity.a, identity.b, identity.c, identity.d, identity.tx, identity.ty));
        var window = new Matrix(1, 0, 0, 1, 0, 0);
        window.scale(3, 3);
        Assert.Equal((3d, 0d, 0d, 3d, 0d, 0d), (window.a, window.b, window.c, window.d, window.tx, window.ty));
        var general = new Matrix(1, 2, 3, 4, 5, 6);
        general.scale(2, 3);
        Assert.Equal((2d, 6d, 6d, 12d, 10d, 18d), (general.a, general.b, general.c, general.d, general.tx, general.ty));
    }

    [Fact]
    public void ColorTransformは恒等既定と指定値を保持する()
    {
        var identity = new ColorTransform();
        Assert.Equal((1d, 1d, 1d, 1d), (identity.redMultiplier, identity.greenMultiplier, identity.blueMultiplier, identity.alphaMultiplier));
        Assert.Equal((0d, 0d, 0d, 0d), (identity.redOffset, identity.greenOffset, identity.blueOffset, identity.alphaOffset));
        var custom = new ColorTransform(0.5, 1, 1, 1, 0, 0, 0, 16);
        Assert.Equal((0.5, 16d), (custom.redMultiplier, custom.alphaOffset));
    }

    // Ruffle f442d833 core/src/avm2/globals/flash/geom/Matrix.as:200-203 translate（tx・ty だけに足す）。
    [Fact]
    public void Matrixのtranslateは平行移動の成分だけに足す()
    {
        var matrix = new Matrix(2, 3, 4, 5, 6, 7);
        matrix.translate(10, -0.5);
        Assert.Equal((2d, 3d, 4d, 5d, 16d, 6.5), (matrix.a, matrix.b, matrix.c, matrix.d, matrix.tx, matrix.ty));
    }

    // 同 :154-171 rotate。期待値は、その式（a'=cos*a−sin*b、b'=sin*a+cos*b、c'=cos*c−sin*d、d'=sin*c+cos*d、tx'=cos*tx−sin*ty、
    // ty'=sin*tx+cos*ty）をここで別に書いて計算する（sin・cos の値そのものは .NET のもの）。角度 0 は恒等。
    [Fact]
    public void Matrixのrotateは今の行列の左から回転を掛ける()
    {
        var still = new Matrix(2, 0.5, -1, 3, 10, 20);
        still.rotate(0);
        Assert.Equal((2d, 0.5, -1d, 3d, 10d, 20d), (still.a, still.b, still.c, still.d, still.tx, still.ty));

        double angle = Math.PI / 6, sin = Math.Sin(angle), cos = Math.Cos(angle);
        var matrix = new Matrix(2, 0.5, -1, 3, 10, 20);
        matrix.rotate(angle);
        Assert.Equal((cos * 2 - sin * 0.5, sin * 2 + cos * 0.5, cos * -1 - sin * 3, sin * -1 + cos * 3, cos * 10 - sin * 20, sin * 10 + cos * 20),
            (matrix.a, matrix.b, matrix.c, matrix.d, matrix.tx, matrix.ty));
        // 向きを取り違えると落ちる数値: π/2 の回転は (1,0,0,1,10,20) を、ほぼ (0,1,−1,0,−20,10) にする（x 軸が y 軸へ。sin(π/2) は 1、
        // cos(π/2) は .NET で 6.1e-17 なので、1e-12 の精度で比べる）。
        var quarter = new Matrix(1, 0, 0, 1, 10, 20);
        quarter.rotate(Math.PI / 2);
        Assert.Equal(0d, quarter.a, 12);
        Assert.Equal(1d, quarter.b, 12);
        Assert.Equal(-1d, quarter.c, 12);
        Assert.Equal(0d, quarter.d, 12);
        Assert.Equal(-20d, quarter.tx, 12);
        Assert.Equal(10d, quarter.ty, 12);
        // 恒等からの回転は (cos, sin, −sin, cos)。
        var identity = new Matrix();
        identity.rotate(angle);
        Assert.Equal((cos, sin, -sin, cos, 0d, 0d), (identity.a, identity.b, identity.c, identity.d, identity.tx, identity.ty));
    }
}
