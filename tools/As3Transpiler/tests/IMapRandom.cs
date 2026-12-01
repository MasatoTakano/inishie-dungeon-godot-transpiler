namespace InishieDungeon.Map;

// 比較対象の純粋クラスをゲーム・Godotから分離するための最小契約。
public interface IMapRandom
{
    int NextInt(int exclusiveUpperBound);
}
