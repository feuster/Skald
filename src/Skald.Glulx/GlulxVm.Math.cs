namespace Skald.Glulx;

public sealed partial class GlulxVm
{
    static float F(uint v) => BitConverter.UInt32BitsToSingle(v);
    static uint U(float f) => BitConverter.SingleToUInt32Bits(f);
    static double D(uint hi, uint lo) => BitConverter.UInt64BitsToDouble((ulong)hi << 32 | lo);

    /// <summary>Stores a double: low word to the first store operand, high word to the second (spec 2.13).</summary>
    void StoreD(int first, double d)
    {
        var b = BitConverter.DoubleToUInt64Bits(d);
        Store(first, (uint)b);
        Store(first + 1, (uint)(b >> 32));
    }

    static uint FloatToInt(double f)
    {
        if (double.IsNaN(f)) return double.IsNegative(f) ? 0x80000000 : 0x7FFFFFFF;   // the sign of a NaN decides the direction of the overflow
        if (f >= 2147483648.0) return 0x7FFFFFFF;
        if (f <= -2147483649.0) return 0x80000000;
        return (uint)(int)f;
    }

    /// <summary>pow with the C rules: pow(1, y) and pow(x, 0) are 1 even for NaN, pow(-1, +-Inf) is 1.</summary>
    static double Pow(double x, double y) => x == 1 || y == 0 || (x == -1 && double.IsInfinity(y)) ? 1 : Math.Pow(x, y);

    static float Pow(float x, float y) => (float)Pow((double)x, (double)y);

    static bool FEq(double a, double b, double eps)
    {
        if (double.IsNaN(a) || double.IsNaN(b) || double.IsNaN(eps)) return false;
        eps = Math.Abs(eps);
        if (double.IsInfinity(a) && double.IsInfinity(b)) return a == b;
        if (double.IsInfinity(eps)) return true;
        return Math.Abs(a - b) <= eps;
    }

    /// <summary>fmod with the quotient rounded toward zero; the sign of a zero quotient follows the operands.</summary>
    static (double rem, double quo) FMod(double a, double b)
    {
        var rem = a % b;
        if (double.IsNaN(rem)) return (double.NaN, double.NaN);
        double quo;
        if (double.IsInfinity(b)) quo = 0;
        else quo = Math.Truncate((a - rem) / b);
        if (quo == 0) quo = (a < 0 || double.IsNegative(a)) ^ (b < 0 || double.IsNegative(b)) ? -0.0 : 0.0;
        return (rem, quo);
    }

    bool ExecMath(uint op)
    {
        switch (op)
        {
            // ---- single precision ----
            case 0x190: Store(1, U((float)(int)L[0])); return true;
            case 0x191: Store(1, FloatToInt(Math.Truncate((double)F(L[0])))); return true;
            case 0x192: Store(1, FloatToInt(Math.Round((double)F(L[0]), MidpointRounding.AwayFromZero))); return true;
            case 0x198: Store(1, U(MathF.Ceiling(F(L[0])))); return true;
            case 0x199: Store(1, U(MathF.Floor(F(L[0])))); return true;
            case 0x1A0: Store(2, U(F(L[0]) + F(L[1]))); return true;
            case 0x1A1: Store(2, U(F(L[0]) - F(L[1]))); return true;
            case 0x1A2: Store(2, U(F(L[0]) * F(L[1]))); return true;
            case 0x1A3: Store(2, U(F(L[0]) / F(L[1]))); return true;
            case 0x1A4:
            {
                var (rem, quo) = FMod(F(L[0]), F(L[1]));
                Store(2, U((float)rem)); Store(3, U((float)quo));
                return true;
            }
            case 0x1A8: Store(1, U(MathF.Sqrt(F(L[0])))); return true;
            case 0x1A9: Store(1, U(MathF.Exp(F(L[0])))); return true;
            case 0x1AA: Store(1, U(MathF.Log(F(L[0])))); return true;
            case 0x1AB: Store(2, U(Pow(F(L[0]), F(L[1])))); return true;
            case 0x1B0: Store(1, U(MathF.Sin(F(L[0])))); return true;
            case 0x1B1: Store(1, U(MathF.Cos(F(L[0])))); return true;
            case 0x1B2: Store(1, U(MathF.Tan(F(L[0])))); return true;
            case 0x1B3: Store(1, U(MathF.Asin(F(L[0])))); return true;
            case 0x1B4: Store(1, U(MathF.Acos(F(L[0])))); return true;
            case 0x1B5: Store(1, U(MathF.Atan(F(L[0])))); return true;
            case 0x1B6: Store(2, U(MathF.Atan2(F(L[0]), F(L[1])))); return true;
            case 0x1C0: if (FEq(F(L[0]), F(L[1]), F(L[2]))) Branch(L[3]); return true;
            case 0x1C1: if (!FEq(F(L[0]), F(L[1]), F(L[2]))) Branch(L[3]); return true;
            case 0x1C2: if (F(L[0]) < F(L[1])) Branch(L[2]); return true;
            case 0x1C3: if (F(L[0]) <= F(L[1])) Branch(L[2]); return true;
            case 0x1C4: if (F(L[0]) > F(L[1])) Branch(L[2]); return true;
            case 0x1C5: if (F(L[0]) >= F(L[1])) Branch(L[2]); return true;
            case 0x1C8: if (float.IsNaN(F(L[0]))) Branch(L[1]); return true;
            case 0x1C9: if (float.IsInfinity(F(L[0]))) Branch(L[1]); return true;

            // ---- double precision (operands: hi, lo; results: S1 = lo, S2 = hi) ----
            case 0x200: StoreD(1, (double)(int)L[0]); return true;
            case 0x201: Store(2, FloatToInt(Math.Truncate(D(L[0], L[1])))); return true;
            case 0x202: Store(2, FloatToInt(Math.Round(D(L[0], L[1]), MidpointRounding.AwayFromZero))); return true;
            case 0x203: StoreD(1, F(L[0])); return true;
            case 0x204: Store(2, U((float)D(L[0], L[1]))); return true;
            case 0x208: StoreD(2, Math.Ceiling(D(L[0], L[1]))); return true;
            case 0x209: StoreD(2, Math.Floor(D(L[0], L[1]))); return true;
            case 0x210: StoreD(4, D(L[0], L[1]) + D(L[2], L[3])); return true;
            case 0x211: StoreD(4, D(L[0], L[1]) - D(L[2], L[3])); return true;
            case 0x212: StoreD(4, D(L[0], L[1]) * D(L[2], L[3])); return true;
            case 0x213: StoreD(4, D(L[0], L[1]) / D(L[2], L[3])); return true;
            case 0x214: StoreD(4, FMod(D(L[0], L[1]), D(L[2], L[3])).rem); return true;
            case 0x215: StoreD(4, FMod(D(L[0], L[1]), D(L[2], L[3])).quo); return true;
            case 0x218: StoreD(2, Math.Sqrt(D(L[0], L[1]))); return true;
            case 0x219: StoreD(2, Math.Exp(D(L[0], L[1]))); return true;
            case 0x21A: StoreD(2, Math.Log(D(L[0], L[1]))); return true;
            case 0x21B: StoreD(4, Pow(D(L[0], L[1]), D(L[2], L[3]))); return true;
            case 0x220: StoreD(2, Math.Sin(D(L[0], L[1]))); return true;
            case 0x221: StoreD(2, Math.Cos(D(L[0], L[1]))); return true;
            case 0x222: StoreD(2, Math.Tan(D(L[0], L[1]))); return true;
            case 0x223: StoreD(2, Math.Asin(D(L[0], L[1]))); return true;
            case 0x224: StoreD(2, Math.Acos(D(L[0], L[1]))); return true;
            case 0x225: StoreD(2, Math.Atan(D(L[0], L[1]))); return true;
            case 0x226: StoreD(4, Math.Atan2(D(L[0], L[1]), D(L[2], L[3]))); return true;
            case 0x230: if (FEq(D(L[0], L[1]), D(L[2], L[3]), D(L[4], L[5]))) Branch(L[6]); return true;
            case 0x231: if (!FEq(D(L[0], L[1]), D(L[2], L[3]), D(L[4], L[5]))) Branch(L[6]); return true;
            case 0x232: if (D(L[0], L[1]) < D(L[2], L[3])) Branch(L[4]); return true;
            case 0x233: if (D(L[0], L[1]) <= D(L[2], L[3])) Branch(L[4]); return true;
            case 0x234: if (D(L[0], L[1]) > D(L[2], L[3])) Branch(L[4]); return true;
            case 0x235: if (D(L[0], L[1]) >= D(L[2], L[3])) Branch(L[4]); return true;
            case 0x238: if (double.IsNaN(D(L[0], L[1]))) Branch(L[2]); return true;
            case 0x239: if (double.IsInfinity(D(L[0], L[1]))) Branch(L[2]); return true;
            default: return false;
        }
    }
}
