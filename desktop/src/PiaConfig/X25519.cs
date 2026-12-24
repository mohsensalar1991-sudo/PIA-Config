using System.Numerics;
using System.Security.Cryptography;

namespace PiaConfig;

public static class X25519
{
    private static readonly BigInteger P = (BigInteger.One << 255) - 19;
    private static readonly BigInteger A24 = 121665;

    public static byte[] ScalarMult(byte[] scalar, byte[] uPoint)
    {
        if (scalar.Length != 32 || uPoint.Length != 32)
        {
            throw new ArgumentException("X25519 inputs must be 32 bytes");
        }
        var k = (byte[])scalar.Clone();
        k[0] &= 248;
        k[31] &= 127;
        k[31] |= 64;
        var u = (byte[])uPoint.Clone();
        u[31] &= 127;

        var x1 = Decode(u);
        var x2 = BigInteger.One;
        var z2 = BigInteger.Zero;
        var x3 = x1;
        var z3 = BigInteger.One;
        int swap = 0;
        for (int t = 254; t >= 0; t--)
        {
            int kt = (k[t >> 3] >> (t & 7)) & 1;
            swap ^= kt;
            if (swap != 0)
            {
                Swap(ref x2, ref x3);
                Swap(ref z2, ref z3);
            }
            swap = kt;

            var a = Mod(x2 + z2);
            var aa = Mod(a * a);
            var b = Mod(x2 - z2);
            var bb = Mod(b * b);
            var e = Mod(aa - bb);
            var c = Mod(x3 + z3);
            var d = Mod(x3 - z3);
            var da = Mod(d * a);
            var cb = Mod(c * b);
            x3 = Mod((da + cb) * (da + cb));
            z3 = Mod(x1 * Mod((da - cb) * (da - cb)));
            x2 = Mod(aa * bb);
            z2 = Mod(e * Mod(aa + A24 * e));
        }
        if (swap != 0)
        {
            Swap(ref x2, ref x3);
            Swap(ref z2, ref z3);
        }
        var res = Mod(x2 * ModPow(z2, P - 2));
        return Encode(res);
    }

    public static byte[] BasePoint()
    {
        var b = new byte[32];
        b[0] = 9;
        return b;
    }

    public static (string PrivateKeyBase64, string PublicKeyBase64) GenerateKeyPair()
    {
        var priv = RandomNumberGenerator.GetBytes(32);
        priv[0] &= 248;
        priv[31] &= 127;
        priv[31] |= 64;
        var pub = ScalarMult(priv, BasePoint());
        return (Convert.ToBase64String(priv), Convert.ToBase64String(pub));
    }

    public static string PublicKeyFromPrivateBase64(string privateKeyBase64)
    {
        var priv = Convert.FromBase64String(privateKeyBase64);
        priv[0] &= 248;
        priv[31] &= 127;
        priv[31] |= 64;
        return Convert.ToBase64String(ScalarMult(priv, BasePoint()));
    }

    private static BigInteger Mod(BigInteger x)
    {
        x %= P;
        if (x < 0) x += P;
        return x;
    }

    private static BigInteger Decode(byte[] bytes) => new BigInteger(bytes, isUnsigned: true, isBigEndian: false);

    private static byte[] Encode(BigInteger value)
    {
        var raw = value.ToByteArray(isUnsigned: true, isBigEndian: false);
        var outBytes = new byte[32];
        Buffer.BlockCopy(raw, 0, outBytes, 0, Math.Min(raw.Length, 32));
        return outBytes;
    }

    private static void Swap(ref BigInteger a, ref BigInteger b)
    {
        var t = a;
        a = b;
        b = t;
    }

    private static BigInteger ModPow(BigInteger value, BigInteger exp)
    {
        BigInteger result = 1;
        value = Mod(value);
        while (exp > 0)
        {
            if ((exp & 1) == 1) result = Mod(result * value);
            value = Mod(value * value);
            exp >>= 1;
        }
        return result;
    }
}
