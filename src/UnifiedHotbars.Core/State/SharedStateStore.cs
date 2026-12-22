namespace UnifiedHotbars.Core.State;

public enum StateStatus
{
    Ready,
    Missing,
    Empty,
    Invalid,
}

public sealed record StateSnapshot(StateStatus Status, SharedState? State, string? Error = null);

/// <summary>
/// The central file. Several game clients may use it at once, so each change re-reads the file and
/// replaces it whole while holding a machine-wide lock.
/// </summary>
public sealed class SharedStateStore(string path)
{
    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(2);

    private StateSnapshot? cached;
    private (DateTime Written, long Length) cachedStamp;

    public string FilePath => path;

    /// <summary>The current content. Only reads the disk when the file has changed.</summary>
    public StateSnapshot Load()
    {
        var file = new FileInfo(path);
        if (!file.Exists)
        {
            cached = null;
            return new StateSnapshot(StateStatus.Missing, null);
        }

        var stamp = (file.LastWriteTimeUtc, file.Length);
        if (cached is not null && stamp == cachedStamp) return cached;

        StateSnapshot result;
        try
        {
            var text = File.ReadAllText(path);
            if (string.IsNullOrWhiteSpace(text))
            {
                result = new StateSnapshot(StateStatus.Empty, null);
            }
            else
            {
                var state = StateSerializer.Read(text);
                result = state.Kind != StateKind.Shared
                    ? new StateSnapshot(StateStatus.Invalid, null, "The file is a character backup, not a shared state.")
                    : state.Groups.Count == 0
                        ? new StateSnapshot(StateStatus.Empty, null)
                        : new StateSnapshot(StateStatus.Ready, state);
            }
        }
        catch (FormatException e)
        {
            result = new StateSnapshot(StateStatus.Invalid, null, e.Message);
        }

        cached = result;
        cachedStamp = stamp;
        return result;
    }

    /// <summary>Changes the file. The action returns false when there turned out to be nothing to change.</summary>
    /// <returns>False when the file has no usable content to change.</returns>
    public bool Update(Func<SharedState, bool> change) => Locked(() =>
    {
        cached = null;
        if (Load().State is not { } state) return false;
        cached = null; // The change below edits this object, and may fail half way.
        if (change(state)) Save(state);
        return true;
    });

    /// <summary>Replaces the whole file.</summary>
    public void Replace(SharedState state) => Locked(() =>
    {
        Save(state);
        return true;
    });

    private void Save(SharedState state)
    {
        cached = null;
        AtomicFile.Write(path, StateSerializer.Write(state));
    }

    private static T Locked<T>(Func<T> action)
    {
        using var mutex = new Mutex(false, @"Local\UnifiedHotbars.SharedState");
        try
        {
            if (!mutex.WaitOne(LockTimeout)) throw new IOException("Another game client is using the shared hotbars file.");
        }
        catch (AbandonedMutexException)
        {
            // The other client closed while holding the lock. The file is replaced whole, so it is still intact.
        }

        try
        {
            return action();
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }
}

internal static class AtomicFile
{
    public static void Write(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + ".tmp";
        File.WriteAllText(temporary, text);
        File.Move(temporary, path, true);
    }
}
