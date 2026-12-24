using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace PiaConfig;

public static class Dpapi
{
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("PiaConfig.Desktop.Credentials.v1");

    [StructLayout(LayoutKind.Sequential)]
    private struct DATA_BLOB
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptProtectData(ref DATA_BLOB pDataIn, IntPtr szDataDescr, ref DATA_BLOB pOptionalEntropy, IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, out DATA_BLOB pDataOut);

    [DllImport("crypt32.dll", SetLastError = true)]
    private static extern bool CryptUnprotectData(ref DATA_BLOB pDataIn, IntPtr ppszDataDescr, ref DATA_BLOB pOptionalEntropy, IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, out DATA_BLOB pDataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr hMem);

    public static byte[] Protect(byte[] plain) => Transform(plain, true);
    public static byte[] Unprotect(byte[] cipher) => Transform(cipher, false);

    private static byte[] Transform(byte[] input, bool protect)
    {
        var inPtr = Marshal.AllocHGlobal(input.Length == 0 ? 1 : input.Length);
        var entPtr = Marshal.AllocHGlobal(Entropy.Length);
        DATA_BLOB outBlob = default;
        try
        {
            if (input.Length > 0) Marshal.Copy(input, 0, inPtr, input.Length);
            Marshal.Copy(Entropy, 0, entPtr, Entropy.Length);
            var inBlob = new DATA_BLOB { cbData = input.Length, pbData = inPtr };
            var entBlob = new DATA_BLOB { cbData = Entropy.Length, pbData = entPtr };
            bool ok = protect
                ? CryptProtectData(ref inBlob, IntPtr.Zero, ref entBlob, IntPtr.Zero, IntPtr.Zero, 0, out outBlob)
                : CryptUnprotectData(ref inBlob, IntPtr.Zero, ref entBlob, IntPtr.Zero, IntPtr.Zero, 0, out outBlob);
            if (!ok)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), protect ? "DPAPI protect failed" : "DPAPI unprotect failed");
            }
            var result = new byte[outBlob.cbData];
            if (outBlob.cbData > 0) Marshal.Copy(outBlob.pbData, result, 0, outBlob.cbData);
            return result;
        }
        finally
        {
            if (outBlob.pbData != IntPtr.Zero) LocalFree(outBlob.pbData);
            if (inPtr != IntPtr.Zero) Marshal.FreeHGlobal(inPtr);
            if (entPtr != IntPtr.Zero) Marshal.FreeHGlobal(entPtr);
        }
    }
}
