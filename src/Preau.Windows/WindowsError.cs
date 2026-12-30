using System.ComponentModel;
using System.Runtime.InteropServices;

namespace Preau.Windows;

internal static class WindowsError
{
    public static void ThrowIfFalse(bool success, string action)
    {
        if (!success)
        {
            throw Create(Marshal.GetLastPInvokeError(), action);
        }
    }

    public static void ThrowIfError(uint code, string action)
    {
        if (code != 0)
        {
            throw Create(unchecked((int)code), action);
        }
    }

    public static Win32Exception Create(int code, string action) =>
        new(code, $"{action} : {Marshal.GetPInvokeErrorMessage(code).Trim()} (0x{code:X})");
}
