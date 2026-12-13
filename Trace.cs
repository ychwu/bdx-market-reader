using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

// Windows SDK x64, evntrace.h and evntcons.h. No packet driver or game memory access.
internal sealed class Trace
{
    const string Api = "advapi32.dll";
    static readonly Guid WebIO = new Guid("50b3e73c-9370-461d-bb9f-26f32d68887d");
    [StructLayout(LayoutKind.Explicit, Size = 112)]
    struct Record
    {
        [FieldOffset(12)] public int Pid;
        [FieldOffset(24)] public Guid Provider;
        [FieldOffset(40)] public ushort Id;
        [FieldOffset(42)] public byte Version;
        [FieldOffset(86)] public ushort Length;
        [FieldOffset(96)] public IntPtr Data;
    }

    [StructLayout(LayoutKind.Explicit, Size = 448)]
    struct Log
    {
        [FieldOffset(8)] public IntPtr Name;
        [FieldOffset(28)] public uint Mode;
        [FieldOffset(424)] public IntPtr Callback;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct Filter { public IntPtr Data; public uint Size, Type; }
    [StructLayout(LayoutKind.Sequential)]
    struct Enable
    {
        public uint Version, Property, Flags;
        public Guid Source;
        public IntPtr Filters;
        public uint Count;
    }

    delegate void Receive(ref Record record);
    [DllImport(Api, CharSet=CharSet.Unicode)] static extern uint StartTraceW(out ulong session, string name, byte[] props);
    [DllImport(Api, CharSet=CharSet.Unicode)] static extern uint ControlTraceW(ulong session, string name, [In, Out] byte[] props, uint control);
    [DllImport(Api)] static extern uint EnableTraceEx2(ulong session, in Guid provider, uint command,
        byte level, ulong any, ulong all, uint timeout, ref Enable options);
    [DllImport(Api, SetLastError=true)] static extern ulong OpenTraceW(ref Log log);
    [DllImport(Api)] static extern uint ProcessTrace(ref ulong trace, uint count, IntPtr start, IntPtr end);
    [DllImport(Api)] static extern uint CloseTrace(ulong trace);

    readonly Dictionary<long, MemoryStream> pending = new Dictionary<long, MemoryStream>();
    readonly ManualResetEvent done = new ManualResetEvent(false);
    Wallet wallet;
    Exception failure;
    int pid;

    internal void Accept(ushort id, byte[] data)
    {
        if (data.Length < 8 || wallet != null) return;
        long request = BitConverter.ToInt64(data, 0);
        if (id == 17)
        {
            pending.Remove(request);
            if (data.Length < 47 || Encoding.ASCII.GetString(data, 32, 5) != "POST\0") return;
            string url = Encoding.Unicode.GetString(data, 37, data.Length - 45).TrimEnd('\0');
            if (Uri.TryCreate(new Uri("https://localhost/"), url, out var uri) &&
                uri.AbsolutePath.Equals("/Trademarket/GetMyWalletList", StringComparison.OrdinalIgnoreCase))
            {
                if (pending.Count >= 8) throw new InvalidDataException();
                pending[request] = new MemoryStream();
            }
            return;
        }
        if (id != 129 || !pending.TryGetValue(request, out var body)) return;
        if (data.Length < 24 || BitConverter.ToInt32(data, 20) != data.Length - 24 ||
            body.Length + data.Length - 24 > Wallet.MaxBytes)
        {
            pending.Remove(request);
            return;
        }
        body.Write(data, 24, data.Length - 24);
        if (body.Length < 4) return;
        int size = BitConverter.ToInt32(body.GetBuffer(), 0);
        if (size > body.Length && size <= Wallet.MaxBytes) return;
        pending.Remove(request);
        if (size != body.Length) return;
        try { wallet = Wallet.Decode(body.ToArray()); }
        catch (InvalidDataException) { return; }
        done.Set();
    }

    void OnRecord(ref Record record)
    {
        try
        {
            if (done.WaitOne(0) || record.Pid != pid || record.Provider != WebIO ||
                record.Version != 0 || (record.Id != 17 && record.Id != 129)) return;
            var bytes = new byte[record.Length];
            Marshal.Copy(record.Data, bytes, 0, bytes.Length);
            Accept(record.Id, bytes);
        }
        catch (Exception error) { failure = error; done.Set(); }
    }

    static void Check(uint status)
    {
        if (status != 0) throw new Win32Exception((int)status);
    }

    static unsafe void EnableGame(ulong session, int game)
    {
        var filter = new Filter { Data = (IntPtr)(&game), Size = 4, Type = 0x80000004 }; // EVENT_FILTER_TYPE_PID
        var options = new Enable { Version = 2, Filters = (IntPtr)(&filter), Count = 1 };
        Check(EnableTraceEx2(session, WebIO, 1, 5, ulong.MaxValue, 0, 5000, ref options));
    }

    internal Wallet Result => wallet;
    internal Wallet Capture()
    {
        var games = Process.GetProcessesByName("BlackDesert64");
        if (games.Length != 1) throw new InvalidOperationException("Open exactly one BDO client");
        using var game = games[0];
        pid = game.Id;
        string name = "BDX-Market-" + Guid.NewGuid().ToString("N");
        var props = new byte[120 + 2048]; // EVENT_TRACE_PROPERTIES followed by the logger name
        void Set(int offset, int value) => BitConverter.GetBytes(value).CopyTo(props, offset);
        Set(0, props.Length);
        Set(44, 0x20000); // WNODE_FLAG_TRACED_GUID
        Set(64, 0x100); // EVENT_TRACE_REAL_TIME_MODE
        Set(68, 1); // one-second flush
        Set(116, 120);
        Receive callback = OnRecord;
        var log = new Log { Name = Marshal.StringToHGlobalUni(name), Mode = 0x10000100,
                            Callback = Marshal.GetFunctionPointerForDelegate(callback) };
        ulong trace = ulong.MaxValue;
        Thread worker = null;
        try
        {
            Check(StartTraceW(out ulong session, name, props));
            try
            {
                trace = OpenTraceW(ref log);
                if (trace == ulong.MaxValue) throw new Win32Exception(Marshal.GetLastWin32Error());
                EnableGame(session, pid);
                worker = new Thread(() =>
                {
                    try { Check(ProcessTrace(ref trace, 1, IntPtr.Zero, IntPtr.Zero)); }
                    catch (Exception error) { failure = error; }
                    finally { done.Set(); }
                }) { IsBackground = true };
                worker.Start();
                if (!done.WaitOne(60000)) throw new TimeoutException();
            }
            finally
            {
                Check(ControlTraceW(session, null, props, 1)); // EVENT_TRACE_CONTROL_STOP
            }
        }
        finally
        {
            if (trace != ulong.MaxValue) CloseTrace(trace);
            if (worker != null && worker.IsAlive && !worker.Join(5000)) throw new TimeoutException();
            Marshal.FreeHGlobal(log.Name);
            GC.KeepAlive(callback);
            done.Dispose();
        }
        if (failure != null) throw failure;
        if (game.HasExited || wallet == null || BitConverter.ToUInt32(props, 88) != 0 ||
            BitConverter.ToUInt32(props, 100) != 0) throw new InvalidDataException();
        return wallet;
    }
}
