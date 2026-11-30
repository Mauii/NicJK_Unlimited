// LoopbackCapture: writes what the default playback device plays (WASAPI loopback) to stdout as raw
// 32-bit float PCM, continuously: silent gaps (nothing playing) are filled with zeros so the stream
// keeps real time. The format goes to stderr as "FORMAT <rate> <channels>". Stops on Ctrl+C, when
// stdout is closed, or after the optional number of seconds given as the first argument.
//   LoopbackCapture.exe [seconds] | ffmpeg -f f32le -ar <rate> -ac <channels> -i pipe:0 ...
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

public static class LoopbackCapture
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCom { }

    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        int NotImpl1();
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
    }

    [Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, int streamFlags, long bufferDuration, long periodicity, IntPtr format, IntPtr sessionGuid);
        [PreserveSig] int GetBufferSize(out uint frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint padding);
        [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
        [PreserveSig] int Reset();
        [PreserveSig] int SetEventHandle(IntPtr handle);
        [PreserveSig] int GetService(ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object service);
    }

    [Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioCaptureClient
    {
        [PreserveSig] int GetBuffer(out IntPtr data, out uint frames, out uint flags, out ulong devicePosition, out ulong qpcPosition);
        [PreserveSig] int ReleaseBuffer(uint frames);
        [PreserveSig] int GetNextPacketSize(out uint frames);
    }

    const int AUDCLNT_SHAREMODE_SHARED = 0;
    const int AUDCLNT_STREAMFLAGS_LOOPBACK = 0x00020000;
    const int AUDCLNT_BUFFERFLAGS_SILENT = 0x2;
    const int CLSCTX_ALL = 23;

    static volatile bool stop;

    // ---- process loopback (Windows 10 2004+): only the audio of one process and its children ----
    [Guid("41D949AB-9862-444A-80F6-C261334DA5EB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IActivateAudioInterfaceCompletionHandler
    {
        [PreserveSig] int ActivateCompleted(IActivateAudioInterfaceAsyncOperation op);
    }

    [Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IActivateAudioInterfaceAsyncOperation
    {
        [PreserveSig] int GetActivateResult(out int activateResult, [MarshalAs(UnmanagedType.IUnknown)] out object activatedInterface);
    }

    [Guid("94ea2b94-e9cc-49e0-c0ff-ee64ca8f5b90"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IAgileObject { }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public class ActivationHandler : IActivateAudioInterfaceCompletionHandler, IAgileObject
    {
        public readonly ManualResetEvent Done = new ManualResetEvent(false);
        public int ActivateCompleted(IActivateAudioInterfaceAsyncOperation op) { Done.Set(); return 0; }
    }

    [DllImport("Mmdevapi.dll", ExactSpelling = true, PreserveSig = false)]
    static extern void ActivateAudioInterfaceAsync([MarshalAs(UnmanagedType.LPWStr)] string deviceInterfacePath,
        [MarshalAs(UnmanagedType.LPStruct)] Guid riid, IntPtr activationParams,
        IActivateAudioInterfaceCompletionHandler completionHandler, out IActivateAudioInterfaceAsyncOperation activationOperation);

    static IAudioClient ActivateProcessLoopback(int pid)
    {
        // AUDIOCLIENT_ACTIVATION_PARAMS { PROCESS_LOOPBACK (1), { pid, INCLUDE_TARGET_PROCESS_TREE (0) } }
        IntPtr p = Marshal.AllocHGlobal(12);
        Marshal.WriteInt32(p, 0, 1); Marshal.WriteInt32(p, 4, pid); Marshal.WriteInt32(p, 8, 0);
        // PROPVARIANT VT_BLOB: vt at 0, blob.cbSize at 8, blob.pBlobData at 16 (64-bit layout)
        IntPtr pv = Marshal.AllocHGlobal(24);
        for (int i = 0; i < 24; i += 4) Marshal.WriteInt32(pv, i, 0);
        Marshal.WriteInt16(pv, 0, 65);
        Marshal.WriteInt32(pv, 8, 12);
        Marshal.WriteIntPtr(pv, 16, p);
        var handler = new ActivationHandler();
        IActivateAudioInterfaceAsyncOperation op;
        ActivateAudioInterfaceAsync("VAD\\Process_Loopback", typeof(IAudioClient).GUID, pv, handler, out op);
        if (!handler.Done.WaitOne(10000)) throw new TimeoutException("process loopback activation timed out");
        int hr; object iface;
        Check(op.GetActivateResult(out hr, out iface), "GetActivateResult");
        Check(hr, "process loopback activation");
        return (IAudioClient)iface;
    }

    [MTAThread]
    static int Main(string[] args)
    {
        // LoopbackCapture.exe [seconds]              everything the default playback device plays
        // LoopbackCapture.exe -pid <id> [seconds]    only process <id> and its child processes
        int pid = 0, a = 0;
        if (args.Length >= 2 && args[0] == "-pid") { pid = int.Parse(args[1]); a = 2; }
        double limitSec = args.Length > a ? double.Parse(args[a], System.Globalization.CultureInfo.InvariantCulture) : 0;
        Console.CancelKeyPress += (s, e) => { e.Cancel = true; stop = true; };
        IAudioClient client;
        IntPtr fmt;
        int streamFlags = AUDCLNT_STREAMFLAGS_LOOPBACK;
        if (pid != 0)
        {
            client = ActivateProcessLoopback(pid);
            // process loopback has no mix format of its own: ask for 48 kHz stereo float, converted by Windows
            fmt = Marshal.AllocHGlobal(18);
            Marshal.WriteInt16(fmt, 0, 3); Marshal.WriteInt16(fmt, 2, 2); Marshal.WriteInt32(fmt, 4, 48000);
            Marshal.WriteInt32(fmt, 8, 48000 * 8); Marshal.WriteInt16(fmt, 12, 8); Marshal.WriteInt16(fmt, 14, 32); Marshal.WriteInt16(fmt, 16, 0);
            streamFlags |= unchecked((int)0x80000000) | 0x08000000;   // AUTOCONVERTPCM | SRC_DEFAULT_QUALITY
        }
        else
        {
            var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            IMMDevice dev;
            Check(en.GetDefaultAudioEndpoint(0 /* eRender */, 1 /* eMultimedia */, out dev), "GetDefaultAudioEndpoint");
            Guid iidClient = typeof(IAudioClient).GUID;
            object o;
            Check(dev.Activate(ref iidClient, CLSCTX_ALL, IntPtr.Zero, out o), "Activate");
            client = (IAudioClient)o;
            Check(client.GetMixFormat(out fmt), "GetMixFormat");
        }
        // WAVEFORMATEX: tag(2) channels(2) rate(4) avgBytes(4) blockAlign(2) bits(2) cbSize(2); EXTENSIBLE subformat at 24
        short tag = Marshal.ReadInt16(fmt, 0);
        int channels = Marshal.ReadInt16(fmt, 2);
        int rate = Marshal.ReadInt32(fmt, 4);
        int blockAlign = Marshal.ReadInt16(fmt, 12);
        int bits = Marshal.ReadInt16(fmt, 14);
        bool isFloat = tag == 3 || (tag == unchecked((short)0xFFFE) && bits == 32 && Marshal.ReadInt32(fmt, 24) == 3);
        if (!isFloat || bits != 32)
        {
            Console.Error.WriteLine("unsupported mix format: tag " + tag + " bits " + bits);
            return 2;
        }
        Check(client.Initialize(AUDCLNT_SHAREMODE_SHARED, streamFlags, 2000000 /* 200 ms */, 0, fmt, IntPtr.Zero), "Initialize");
        Guid iidCapture = typeof(IAudioCaptureClient).GUID;
        object c;
        Check(client.GetService(ref iidCapture, out c), "GetService");
        var cap = (IAudioCaptureClient)c;
        Console.Error.WriteLine("FORMAT " + rate + " " + channels);
        Console.Error.Flush();

        Stream outp = Console.OpenStandardOutput();
        byte[] buf = new byte[rate * blockAlign];          // up to one second
        byte[] zeros = new byte[rate * blockAlign / 10];   // 100 ms of silence
        var sw = System.Diagnostics.Stopwatch.StartNew();
        // packets carry their capture time as a QPC position in 100 ns units: sample 0 of the output is this moment
        double start100ns = System.Diagnostics.Stopwatch.GetTimestamp() * 1e7 / System.Diagnostics.Stopwatch.Frequency;
        long framesOut = 0;
        Check(client.Start(), "Start");
        // wall-clock time of sample 0 (Unix seconds), to line the audio up with a separately recorded video
        Console.Error.WriteLine("START " + (DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds.ToString("F3", System.Globalization.CultureInfo.InvariantCulture));
        Console.Error.Flush();
        try
        {
            while (!stop)
            {
                if (limitSec > 0 && sw.Elapsed.TotalSeconds >= limitSec) break;
                uint packet;
                Check(cap.GetNextPacketSize(out packet), "GetNextPacketSize");
                while (packet > 0)
                {
                    IntPtr data; uint frames, flags; ulong p1, p2;
                    Check(cap.GetBuffer(out data, out frames, out flags, out p1, out p2), "GetBuffer");
                    int bytes = (int)frames * blockAlign;
                    if (bytes > buf.Length) buf = new byte[bytes];
                    if ((flags & AUDCLNT_BUFFERFLAGS_SILENT) != 0) Array.Clear(buf, 0, bytes);
                    else Marshal.Copy(data, buf, 0, bytes);
                    cap.ReleaseBuffer(frames);
                    // place the packet at its real capture time: pad the silent gap before it (nothing was playing)
                    long target = (long)((p2 - start100ns) / 1e7 * rate);
                    while (p2 > 0 && framesOut < target - rate / 500)
                    {
                        int n = (int)Math.Min(target - framesOut, zeros.Length / blockAlign);
                        outp.Write(zeros, 0, n * blockAlign);
                        framesOut += n;
                    }
                    outp.Write(buf, 0, bytes);
                    framesOut += frames;
                    Check(cap.GetNextPacketSize(out packet), "GetNextPacketSize");
                }
                // loopback delivers nothing while nothing plays: keep the stream in real time with silence
                long due = (long)(sw.Elapsed.TotalSeconds * rate) - rate / 4;   // stay 250 ms behind real time: later packets fill exactly
                while (framesOut < due)
                {
                    int n = (int)Math.Min(due - framesOut, zeros.Length / blockAlign);
                    outp.Write(zeros, 0, n * blockAlign);
                    framesOut += n;
                }
                outp.Flush();
                Thread.Sleep(10);
            }
        }
        catch (IOException) { /* reader closed the pipe */ }
        client.Stop();
        try { outp.Flush(); outp.Close(); } catch (IOException) { }
        return 0;
    }

    static void Check(int hr, string what)
    {
        if (hr < 0) throw new COMException(what + " failed", hr);
    }
}


