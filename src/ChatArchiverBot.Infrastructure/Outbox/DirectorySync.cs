using System.Runtime.InteropServices;

namespace ChatArchiverBot.Infrastructure.Outbox;

/// <summary>
/// Makes a new file survive a power failure. Flushing the file saves its content, not its name:
/// the name lives in the folder, and on Linux the folder has to be flushed too. Without this a
/// batch could be confirmed to Telegram and its file be gone after the power comes back.
/// </summary>
internal static class DirectorySync
{
    private const int ReadOnly = 0;

    /// <summary>What a file system that cannot flush a folder answers; there the name is as safe as it gets.</summary>
    private const int NotSupported = 22;
    private static bool _unavailable;

    /// <summary>Does nothing where the system has no such call.</summary>
    /// <exception cref="IOException">The folder could not be flushed: the batch that waits for it must not be confirmed.</exception>
    public static void Flush(string directory)
    {
        if (_unavailable || !OperatingSystem.IsLinux())
        {
            return;
        }

        try
        {
            FlushOnLinux(directory);
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            _unavailable = true;
        }
    }

    private static void FlushOnLinux(string directory)
    {
        int handle = Open(directory, ReadOnly);
        if (handle < 0)
        {
            throw Failure("opened", Marshal.GetLastPInvokeError());
        }

        int result = Sync(handle);
        int error = Marshal.GetLastPInvokeError();
        _ = Close(handle);
        if (result != 0 && error != NotSupported)
        {
            throw Failure("flushed", error);
        }
    }

    private static IOException Failure(string step, int error) =>
        new($"A folder of the queue could not be {step} to make a new file last (system error {error}).");

    [DllImport("libc", EntryPoint = "open", SetLastError = true, BestFitMapping = false, ThrowOnUnmappableChar = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);

    [DllImport("libc", EntryPoint = "fsync", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int Sync(int handle);

    [DllImport("libc", EntryPoint = "close", SetLastError = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
    private static extern int Close(int handle);
}
