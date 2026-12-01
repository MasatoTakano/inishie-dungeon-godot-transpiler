// ASTからの自動生成。手編集禁止。
// 原文: MTrandom.as / LF正規化テキストSHA256: e404359e7bd23cb44381dc0035844863beed96403e252279dcc3410a9896a697
// 宣言表の入力: 1ファイル / 入力集合指紋SHA256: ee365802b1a579609509be47734c8f1008ba815ddeaafdd44a3a3a2af58e35c5
// クラスEmbed（MTrandom.as:5）を生成物へ含めない: source="/_assets/assets.swf" symbol="symbol318"
#nullable disable
#pragma warning disable CS0162, CS0168, CS0169, CS0183, CS0184, CS0219, CS0414, CS0649, CS1717
using __as3_R = global::As3Transpiler.Runtime;
namespace As3Transpiler.Generated;
public class @MTrandom : __as3_R.@Sprite
{
    #line 8 "MTrandom.as"
    private int @MT_N = 624;
    #line 10 "MTrandom.as"
    private int @MT_M = 397;
    #line 12 "MTrandom.as"
    private uint @MATRIX_A = 2567483615u;
    #line 14 "MTrandom.as"
    private uint @UPPER_MASK = 2147483648u;
    #line 16 "MTrandom.as"
    private uint @LOWER_MASK = 2147483647u;
    #line 18 "MTrandom.as"
    private int @mti = 0;
    #line 20 "MTrandom.as"
    private __as3_R.AsVector<uint> @mt = null;
    #line 22 "MTrandom.as"
    public uint @index = 0u;
    #line 24 "MTrandom.as"
    public int @seed = 0;
    #line hidden
    protected @MTrandom(__as3_R.FlashEnvironment __as3_environment) : base(__as3_environment) { }
    public static @MTrandom __as3_new_MTrandom(__as3_R.FlashEnvironment __as3_environment, int @param1)
    {
        @MTrandom __as3_instance = new @MTrandom(__as3_environment);
        __as3_instance.__as3_construct_MTrandom(@param1);
        return __as3_instance;
    }
    #line 26 "MTrandom.as"
    protected void __as3_construct_MTrandom(int @param1)
    {
        unchecked
        {
            #line 28 "MTrandom.as"
            this.@mt = new __as3_R.AsVector<uint>(624u, true);
            #line 29 "MTrandom.as"
            this.__as3_construct_Sprite();
            #line 30 "MTrandom.as"
            this.@seed = @param1;
            #line 31 "MTrandom.as"
            this.@index = 0u;
            #line 32 "MTrandom.as"
            this.@initialize(@param1);
        }
    }
    #line 35 "MTrandom.as"
    private object @initialize(int @param1)
    {
        unchecked
        {
            uint @_loc2_ = 0u;
            uint @_loc3_ = 0u;
            uint @_loc4_ = 0u;
            uint @_loc5_ = 0u;
            uint @_loc6_ = 0u;
            uint @_loc7_ = 0u;
            uint @_loc8_ = 0u;
            uint @_loc9_ = 0u;
            __as3_R.AsVector<uint> __as3_t0 = default;
            int __as3_t1 = default;
            #line 37 "MTrandom.as"
            @_loc2_ = 0u;
            #line 38 "MTrandom.as"
            @_loc3_ = 0u;
            #line 39 "MTrandom.as"
            @_loc4_ = 0u;
            #line 40 "MTrandom.as"
            @_loc5_ = 0u;
            #line 41 "MTrandom.as"
            @_loc6_ = 0u;
            #line 42 "MTrandom.as"
            @_loc7_ = 0u;
            #line 43 "MTrandom.as"
            @_loc8_ = 0u;
            #line 44 "MTrandom.as"
            @_loc9_ = 0u;
            #line 45 "MTrandom.as"
            this.@mti = __as3_R.AsOps.ToInt32(((double)(this.@MT_N) + 1d));
            #line 46 "MTrandom.as"
            this.@mt[0] = ((uint)(__as3_R.AsOps.BitAnd((double)(@param1), 4294967295d)));
            #line 47 "MTrandom.as"
            this.@mti = 1;
            #line 48 "MTrandom.as"
            while ((this.@mti < this.@MT_N))
            {
                #line 50 "MTrandom.as"
                @_loc2_ = 1812433253u;
                #line 51 "MTrandom.as"
                @_loc3_ = (((uint)(__as3_R.AsOps.BitXor((double)(this.@mt[((double)(this.@mti) - 1d)]), (double)(__as3_R.AsOps.UnsignedShiftRight((double)(this.@mt[((double)(this.@mti) - 1d)]), 30d))))));
                #line 52 "MTrandom.as"
                @_loc4_ = (((uint)(__as3_R.AsOps.BitAnd((double)(@_loc2_), 65535d))));
                #line 53 "MTrandom.as"
                @_loc5_ = (__as3_R.AsOps.UnsignedShiftRight((double)(@_loc2_), 16d));
                #line 54 "MTrandom.as"
                @_loc6_ = (((uint)(__as3_R.AsOps.BitAnd((double)(@_loc3_), 65535d))));
                #line 55 "MTrandom.as"
                @_loc7_ = (__as3_R.AsOps.UnsignedShiftRight((double)(@_loc3_), 16d));
                #line 56 "MTrandom.as"
                @_loc8_ = (__as3_R.AsOps.ToUInt32((((double)(@_loc4_) * (double)(@_loc6_)) + (double)(this.@mti))));
                #line 57 "MTrandom.as"
                @_loc9_ = (__as3_R.AsOps.ToUInt32((((double)(__as3_R.AsOps.UnsignedShiftRight((double)(@_loc8_), 16d)) + (double)(__as3_R.AsOps.BitAnd(((double)(@_loc4_) * (double)(@_loc7_)), 65535d))) + (double)(__as3_R.AsOps.BitAnd(((double)(@_loc5_) * (double)(@_loc6_)), 65535d)))));
                #line 58 "MTrandom.as"
                this.@mt[this.@mti] = ((uint)((__as3_R.AsOps.ShiftLeft((double)(@_loc9_), 16d) | __as3_R.AsOps.BitAnd((double)(@_loc8_), 65535d))));
                #line 59 "MTrandom.as"
                (__as3_t0 = this.@mt)[(__as3_t1 = this.@mti)] = ((uint)(__as3_R.AsOps.BitAnd((double)(__as3_t0[__as3_t1]), 4294967295d)));
                #line 60 "MTrandom.as"
                ++this.@mti;
            }
            return __as3_R.AsOps.Undefined;
        }
    }
    #line 64 "MTrandom.as"
    public virtual object @getInt32()
    {
        unchecked
        {
            double @_loc1_ = double.NaN;
            object @_loc3_ = __as3_R.AsOps.Undefined;
            __as3_R.AsVector<uint> @_loc2_ = null;
            #line 66 "MTrandom.as"
            @_loc1_ = double.NaN;
            #line 67 "MTrandom.as"
            @_loc3_ = __as3_R.AsOps.Undefined;
            #line 68 "MTrandom.as"
            @_loc2_ = __as3_R.AsVector<uint>.Of(0u, this.@MATRIX_A);
            #line 69 "MTrandom.as"
            ++this.@index;
            #line 70 "MTrandom.as"
            if ((this.@mti >= this.@MT_N))
            {
                #line 72 "MTrandom.as"
                if (((double)(this.@mti) == ((double)(this.@MT_N) + 1d)))
                {
                    #line 74 "MTrandom.as"
                    this.@initialize(5489);
                }
                #line 76 "MTrandom.as"
                @_loc3_ = (object)0d;
                #line 77 "MTrandom.as"
                while (__as3_R.AsOps.Lt(@_loc3_, (object)(((double)(this.@MT_N) - (double)(this.@MT_M)))))
                {
                    #line 79 "MTrandom.as"
                    @_loc1_ = (double)((__as3_R.AsOps.BitAnd(__as3_R.AsOps.GetIndex((object)(this.@mt), @_loc3_), (object)(double)(this.@UPPER_MASK)) | __as3_R.AsOps.BitAnd(__as3_R.AsOps.GetIndex((object)(this.@mt), __as3_R.AsOps.Add(@_loc3_, (object)1d)), (object)(double)(this.@LOWER_MASK))));
                    #line 80 "MTrandom.as"
                    __as3_R.AsOps.SetIndex((object)(this.@mt), @_loc3_, (object)(double)(__as3_R.AsOps.BitXor((double)(__as3_R.AsOps.BitXor(__as3_R.AsOps.GetIndex((object)(this.@mt), __as3_R.AsOps.Add(@_loc3_, (object)(double)(this.@MT_M))), (object)(double)(__as3_R.AsOps.UnsignedShiftRight(@_loc1_, 1d)))), (double)(@_loc2_[__as3_R.AsOps.BitAnd(@_loc1_, 1d)]))));
                    #line 81 "MTrandom.as"
                    __as3_R.AsOps.Increment(ref @_loc3_, 1d, true);
                }
                #line 83 "MTrandom.as"
                while (__as3_R.AsOps.Lt(@_loc3_, (object)(((double)(this.@MT_N) - 1d))))
                {
                    #line 85 "MTrandom.as"
                    @_loc1_ = (double)((__as3_R.AsOps.BitAnd(__as3_R.AsOps.GetIndex((object)(this.@mt), @_loc3_), (object)(double)(this.@UPPER_MASK)) | __as3_R.AsOps.BitAnd(__as3_R.AsOps.GetIndex((object)(this.@mt), __as3_R.AsOps.Add(@_loc3_, (object)1d)), (object)(double)(this.@LOWER_MASK))));
                    #line 86 "MTrandom.as"
                    __as3_R.AsOps.SetIndex((object)(this.@mt), @_loc3_, (object)(double)(__as3_R.AsOps.BitXor((double)(__as3_R.AsOps.BitXor(__as3_R.AsOps.GetIndex((object)(this.@mt), __as3_R.AsOps.Add(@_loc3_, (object)(((double)(this.@MT_M) - (double)(this.@MT_N))))), (object)(double)(__as3_R.AsOps.UnsignedShiftRight(@_loc1_, 1d)))), (double)(@_loc2_[__as3_R.AsOps.BitAnd(@_loc1_, 1d)]))));
                    #line 87 "MTrandom.as"
                    __as3_R.AsOps.Increment(ref @_loc3_, 1d, true);
                }
                #line 89 "MTrandom.as"
                @_loc1_ = (double)((__as3_R.AsOps.BitAnd((double)(this.@mt[((double)(this.@MT_N) - 1d)]), (double)(this.@UPPER_MASK)) | __as3_R.AsOps.BitAnd((double)(this.@mt[0]), (double)(this.@LOWER_MASK))));
                #line 90 "MTrandom.as"
                this.@mt[((double)(this.@MT_N) - 1d)] = ((uint)(__as3_R.AsOps.BitXor((double)(__as3_R.AsOps.BitXor((double)(this.@mt[((double)(this.@MT_M) - 1d)]), (double)(__as3_R.AsOps.UnsignedShiftRight(@_loc1_, 1d)))), (double)(@_loc2_[__as3_R.AsOps.BitAnd(@_loc1_, 1d)]))));
                #line 91 "MTrandom.as"
                this.@mti = 0;
            }
            #line 93 "MTrandom.as"
            @_loc1_ = (double)(this.@mt[(this.@mti++)]);
            #line 94 "MTrandom.as"
            @_loc1_ = (double)(__as3_R.AsOps.BitXor(@_loc1_, (double)(__as3_R.AsOps.UnsignedShiftRight(@_loc1_, 11d))));
            #line 95 "MTrandom.as"
            @_loc1_ = (double)(__as3_R.AsOps.BitXor(@_loc1_, (double)(__as3_R.AsOps.BitAnd((double)(__as3_R.AsOps.ShiftLeft(@_loc1_, 7d)), 2636928640d))));
            #line 96 "MTrandom.as"
            @_loc1_ = (double)(__as3_R.AsOps.BitXor(@_loc1_, (double)(__as3_R.AsOps.BitAnd((double)(__as3_R.AsOps.ShiftLeft(@_loc1_, 15d)), 4022730752d))));
            #line 97 "MTrandom.as"
            return (object)(double)(__as3_R.AsOps.BitXor(@_loc1_, (double)(__as3_R.AsOps.UnsignedShiftRight(@_loc1_, 18d))));
        }
    }
    #line 100 "MTrandom.as"
    public virtual int @nextInt(int @param1)
    {
        unchecked
        {
            double @_loc2_ = double.NaN;
            #line 102 "MTrandom.as"
            @_loc2_ = __as3_R.AsOps.Multiply(this.@getInt32(), (object)((1d / 4294967296d)));
            #line 103 "MTrandom.as"
            if ((@_loc2_ < 0d))
            {
                #line 105 "MTrandom.as"
                @_loc2_ = (@_loc2_ + 1d);
            }
            #line 107 "MTrandom.as"
            return __as3_R.AsOps.ToInt32((@_loc2_ * (double)(@param1)));
        }
    }
    #line 110 "MTrandom.as"
    public virtual double @nextInt2(int @param1)
    {
        unchecked
        {
            double @_loc2_ = double.NaN;
            #line 112 "MTrandom.as"
            @_loc2_ = __as3_R.AsOps.Multiply(this.@getInt32(), (object)((1d / 4294967296d)));
            #line 113 "MTrandom.as"
            if ((@_loc2_ < 0d))
            {
                #line 115 "MTrandom.as"
                @_loc2_ = (@_loc2_ + 1d);
            }
            #line 117 "MTrandom.as"
            return (@_loc2_ * (double)(@param1));
        }
    }
}
#line default
