using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace SuperMetroid.RebirthDiagnostic;

/// <summary>
/// Cuts a CPU recording down to the game's own thread switches (#4907): Windows' trace relogger reads the recording and
/// writes every event again but the thread switches in which no thread of the game's process goes off or on the CPU.
/// The game's threads are known from the recording's own thread events, which say each thread's process as it starts
/// (or as the recording begins) and when it ends.
/// </summary>
internal static partial class GameSwitchesFilter
{
    /// <summary>Copies <paramref name="recording"/> into <paramref name="filtered"/> but for every thread switch no thread of process <paramref name="game"/> takes part in.</summary>
    /// <exception cref="COMException">The relogger failed.</exception>
    public static void Filter(string recording, string filtered, int game)
    {
        Check(CoInitializeEx(0, MultiThreaded), "CoInitializeEx", allowFalse: true);
        Guid relogger = TraceReloggerClass, reloggerInterface = typeof(ITraceRelogger).GUID;
        Check(CoCreateInstance(relogger, 0, InProcessServer, reloggerInterface, out nint instance), "CoCreateInstance(TraceRelogger)");
        var wrappers = new StrategyBasedComWrappers();
        var traces = (ITraceRelogger)wrappers.GetOrCreateObjectForComInstance(instance, CreateObjectFlags.None);
        Marshal.Release(instance);

        var callback = new KeepGameSwitches((uint)game);
        traces.AddLogfileTraceStream(recording, 0, out _);
        traces.SetOutputFilename(filtered);
        // Written whole: the relogger otherwise compresses its buffers itself, which left ZPAQ almost nothing to take.
        traces.SetCompressionMode(false);
        traces.RegisterCallback(callback);
        try
        {
            traces.ProcessTrace();
        }
        catch (COMException failed) when (callback.Failure is { } failure)
        {
            throw new InvalidOperationException("Cutting the recording down to the game's thread switches failed.", new AggregateException(failure, failed));
        }

        if (callback.Failure is { } unreported)
            throw new InvalidOperationException("Cutting the recording down to the game's thread switches failed.", unreported);
    }

    /// <summary>The kernel's class of thread events, and the types of them read here.</summary>
    private static readonly Guid ThreadEvents = new("3d6fa8d1-fe05-11d0-9dda-00c04fd7ba7c");
    private const byte ThreadStart = 1, ThreadEnd = 2, ThreadRundownStart = 3, ThreadRundownEnd = 4, ContextSwitch = 36;

    /// <summary>Passes every event on to the relogger's output but the thread switches the game takes no part in.</summary>
    [GeneratedComClass]
    private sealed unsafe partial class KeepGameSwitches(uint game) : ITraceEventCallback
    {
        /// <summary>The game's threads now.</summary>
        private readonly HashSet<uint> _gameThreads = [];

        /// <summary>A failure within a callback, which the relogger hears only as a failing code.</summary>
        public Exception? Failure { get; private set; }

        public void OnBeginProcessTrace(ITraceEvent headerEvent, ITraceRelogger relogger)
        {
        }

        public void OnFinalizeProcessTrace(ITraceRelogger relogger)
        {
        }

        public void OnEvent(ITraceEvent traceEvent, ITraceRelogger relogger)
        {
            try
            {
                traceEvent.GetEventRecord(out nint pointer);
                var record = (EventRecord*)pointer;
                if (record->ProviderId != ThreadEvents || Keeps(record))
                    relogger.Inject(traceEvent);
            }
            catch (Exception exception)
            {
                // The callback's boundary: the failure is kept for the caller, and the relogger stopped by its code.
                Failure ??= exception;
                throw;
            }
        }

        /// <summary>Notes the game's threads from a thread event, and answers whether to keep it: every one but a switch the game takes no part in.</summary>
        private bool Keeps(EventRecord* record)
        {
            byte* data = (byte*)record->UserData;
            switch (record->Opcode)
            {
                case ThreadStart or ThreadRundownStart when record->UserDataLength >= 8:
                    if (*(uint*)data == game)
                        _gameThreads.Add(*(uint*)(data + 4));
                    return true;
                case ThreadEnd or ThreadRundownEnd when record->UserDataLength >= 8:
                    _gameThreads.Remove(*(uint*)(data + 4));
                    return true;
                case ContextSwitch when record->UserDataLength >= 8:
                    return _gameThreads.Contains(*(uint*)data) || _gameThreads.Contains(*(uint*)(data + 4));
                default:
                    return true;
            }
        }
    }

    private static void Check(int result, string what, bool allowFalse = false)
    {
        if (result < 0 || (result == 1 && !allowFalse))
            throw new COMException($"{what} failed.", result);
    }

    private const uint MultiThreaded = 0, InProcessServer = 1;

    private static readonly Guid TraceReloggerClass = new("7b40792d-05ff-44c4-9058-f440c71f17d4");

    [LibraryImport("ole32.dll")]
    private static partial int CoInitializeEx(nint reserved, uint concurrency);

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(in Guid classId, nint outer, uint context, in Guid interfaceId, out nint instance);

    /// <summary>An event as ETW hands it over (EVENT_RECORD): its header, buffer context and data.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct EventRecord
    {
        public ushort Size, HeaderType, Flags, EventProperty;
        public uint ThreadId, ProcessId;
        public long TimeStamp;
        public Guid ProviderId;
        public ushort Id;
        public byte Version, Channel, Level, Opcode;
        public ushort Task;
        public ulong Keyword;
        public ulong ProcessorTime;
        public Guid ActivityId;
        public byte ProcessorNumber, Alignment;
        public ushort LoggerId;
        public ushort ExtendedDataCount, UserDataLength;
        public nint ExtendedData, UserData, UserContext;
    }
}

/// <summary>Windows' trace relogger (ITraceRelogger): reads traces and writes the events given it again.</summary>
[GeneratedComInterface]
[Guid("F754AD43-3BCC-4286-8009-9C5DA214E84E")]
internal partial interface ITraceRelogger
{
    void AddLogfileTraceStream([MarshalAs(UnmanagedType.BStr)] string logfileName, nint userContext, out ulong traceHandle);

    void AddRealtimeTraceStream([MarshalAs(UnmanagedType.BStr)] string loggerName, nint userContext, out ulong traceHandle);

    void RegisterCallback(ITraceEventCallback callback);

    void Inject(ITraceEvent traceEvent);

    void CreateEventInstance(ulong traceHandle, uint flags, out ITraceEvent traceEvent);

    void ProcessTrace();

    void SetOutputFilename([MarshalAs(UnmanagedType.BStr)] string logfileName);

    void SetCompressionMode([MarshalAs(UnmanagedType.U1)] bool useCompression);

    void Cancel();
}

/// <summary>One event the relogger reads (ITraceEvent).</summary>
[GeneratedComInterface]
[Guid("8CC97F40-9028-4FF3-9B62-7D1F79CA7BCB")]
internal partial interface ITraceEvent
{
    void Clone(out ITraceEvent newEvent);

    void GetUserContext(out nint userContext);

    void GetEventRecord(out nint eventRecord);

    void SetPayload(nint payload, uint payloadSize);

    void SetEventDescriptor(nint eventDescriptor);

    void SetProcessId(uint processId);

    void SetProcessorIndex(uint processorIndex);

    void SetThreadId(uint threadId);

    void SetThreadTimes(uint kernelTime, uint userTime);

    void SetActivityId(nint activityId);

    void SetTimeStamp(nint timeStamp);

    void SetProviderId(nint providerId);
}

/// <summary>What the relogger calls as it reads (ITraceEventCallback).</summary>
[GeneratedComInterface]
[Guid("3ED25501-593F-43E9-8F38-3AB46F5A4A52")]
internal partial interface ITraceEventCallback
{
    void OnBeginProcessTrace(ITraceEvent headerEvent, ITraceRelogger relogger);

    void OnFinalizeProcessTrace(ITraceRelogger relogger);

    void OnEvent(ITraceEvent traceEvent, ITraceRelogger relogger);
}
