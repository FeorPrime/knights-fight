using System.Runtime.InteropServices;

namespace Kf.Sdk;

public sealed record OpenDuel(string Id, string Challenger, string OpenedAt)
{
    internal static unsafe OpenDuel FromNative(NativeOpenDuel duel) => new(
        Marshal.PtrToStringUTF8((IntPtr)duel.Id)!, Marshal.PtrToStringUTF8((IntPtr)duel.Challenger)!,
        Marshal.PtrToStringUTF8((IntPtr)duel.OpenedAt)!);
}
