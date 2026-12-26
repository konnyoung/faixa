using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace Faixa;

/// <summary>Ligação mínima com o runtime NDI instalado no computador. O Faixa não distribui o NDI.</summary>
public static class Ndi
{
    const string Lib = "Processing.NDI.Lib.x64.dll";
    const int BGRA = 'B' | 'G' << 8 | 'R' << 16 | 'A' << 24;

    [StructLayout(LayoutKind.Sequential)] struct SendCreate { public IntPtr Name, Groups; [MarshalAs(UnmanagedType.I1)] public bool ClockVideo, ClockAudio; }
    [StructLayout(LayoutKind.Sequential)]
    struct Video
    {
        public int X, Y, FourCC, RateN, RateD; public float Aspect; public int Format; public long Timecode;
        public IntPtr Data; public int Stride; public IntPtr Metadata; public long Timestamp;
    }
    [StructLayout(LayoutKind.Sequential)] struct Source { public IntPtr Name, Url; }
    [StructLayout(LayoutKind.Sequential)] struct FindCreate { [MarshalAs(UnmanagedType.I1)] public bool Local; public IntPtr Groups, Ips; }
    [StructLayout(LayoutKind.Sequential)] struct RecvCreate { public Source Src; public int Color, Bandwidth; [MarshalAs(UnmanagedType.I1)] public bool Fields; public IntPtr Name; }

    [DllImport(Lib)] [return: MarshalAs(UnmanagedType.I1)] static extern bool NDIlib_initialize();
    [DllImport(Lib)] static extern IntPtr NDIlib_send_create(ref SendCreate s);
    [DllImport(Lib)] static extern void NDIlib_send_destroy(IntPtr p);
    [DllImport(Lib)] static extern void NDIlib_send_send_video_v2(IntPtr p, ref Video v);
    [DllImport(Lib)] static extern int NDIlib_send_get_no_connections(IntPtr p, uint timeout);
    [DllImport(Lib)] static extern IntPtr NDIlib_find_create_v2(ref FindCreate f);
    [DllImport(Lib)] static extern void NDIlib_find_destroy(IntPtr p);
    [DllImport(Lib)] [return: MarshalAs(UnmanagedType.I1)] static extern bool NDIlib_find_wait_for_sources(IntPtr p, uint timeout);
    [DllImport(Lib)] static extern IntPtr NDIlib_find_get_current_sources(IntPtr p, out uint n);
    [DllImport(Lib)] static extern IntPtr NDIlib_recv_create_v3(ref RecvCreate r);
    [DllImport(Lib)] static extern void NDIlib_recv_destroy(IntPtr p);
    [DllImport(Lib)] static extern int NDIlib_recv_capture_v2(IntPtr p, ref Video v, IntPtr a, IntPtr m, uint timeout);
    [DllImport(Lib)] static extern void NDIlib_recv_free_video_v2(IntPtr p, ref Video v);

    /// <summary>De onde vêm as variáveis do Windows; trocado no teste.</summary>
    public static Func<string, EnvironmentVariableTarget, string> Var = Environment.GetEnvironmentVariable;
    sealed class Missing : InvalidOperationException { public Missing() : base(Tr("O NDI não está instalado neste computador.")) { } }
    /// <summary>Se o NDI existe no computador. Outros problemas aparecem ao ligar a saída.</summary>
    public static bool Installed { get { try { Init(); return true; } catch (Missing) { return false; } catch (InvalidOperationException) { return true; } } }

    static bool ready;
    static Ndi() => NativeLibrary.SetDllImportResolver(typeof(Ndi).Assembly, (string name, Assembly a, DllImportSearchPath? s) =>
    {
        if (name != Lib) return IntPtr.Zero;
        // as do usuário e da máquina vêm do registro: acham um NDI instalado depois que o Faixa abriu
        foreach (var v in new[] { "V6", "V5" })
            foreach (var t in new[] { EnvironmentVariableTarget.Process, EnvironmentVariableTarget.User, EnvironmentVariableTarget.Machine })
                if (Var("NDI_RUNTIME_DIR_" + v, t) is { Length: > 0 } dir && NativeLibrary.TryLoad(Path.Combine(dir, Lib), out var h)) return h;
        return IntPtr.Zero;
    });

    static void Init()
    {
        if (ready) return;
        try { ready = NDIlib_initialize(); }
        catch (DllNotFoundException) { throw new Missing(); }
        if (!ready) throw new InvalidOperationException(Tr("O NDI não pôde iniciar neste computador."));
    }

    public sealed class Sender : IDisposable
    {
        IntPtr p, name;
        public Sender(string n)
        {
            Init(); name = Marshal.StringToCoTaskMemUTF8(n);
            var c = new SendCreate { Name = name, ClockVideo = true };
            p = NDIlib_send_create(ref c);
            if (p == IntPtr.Zero) { Marshal.FreeCoTaskMem(name); throw new InvalidOperationException(TrF($"O NDI recusou a saída \"{n}\". Já existe outra com esse nome?")); }
        }
        /// <summary>Espera o necessário para manter o ritmo de quadros.</summary>
        public void Send(IntPtr data, int w, int h, int fps)
        {
            var v = new Video { X = w, Y = h, FourCC = BGRA, RateN = fps * 1000, RateD = 1000, Aspect = (float)w / h, Format = 1, Timecode = long.MaxValue, Data = data, Stride = w * 4 };
            NDIlib_send_send_video_v2(p, ref v);
        }
        public int Connections => p == IntPtr.Zero ? 0 : NDIlib_send_get_no_connections(p, 0);
        public void Dispose() { if (p == IntPtr.Zero) return; NDIlib_send_destroy(p); p = IntPtr.Zero; Marshal.FreeCoTaskMem(name); }
    }

    /// <summary>Recebe a fonte por alguns segundos e conta quadros, quadros diferentes do anterior e o maior intervalo. Usado só no teste.</summary>
    public static (double PerSecond, double Changed, double MaxGapMs) Measure(string contains, double seconds, Action ready)
    {
        Init(); var fc = new FindCreate { Local = true }; var f = NDIlib_find_create_v2(ref fc); var recv = IntPtr.Zero;
        try
        {
            var end = DateTime.Now.AddSeconds(12);
            while (recv == IntPtr.Zero && DateTime.Now < end)
            {
                NDIlib_find_wait_for_sources(f, 500); var arr = NDIlib_find_get_current_sources(f, out var n);
                for (int i = 0; i < n && recv == IntPtr.Zero; i++)
                { var s = Marshal.PtrToStructure<Source>(arr + i * Marshal.SizeOf<Source>()); if ((Marshal.PtrToStringUTF8(s.Name) ?? "").Contains(contains)) { var rc = new RecvCreate { Src = s, Color = 0, Bandwidth = 100 }; recv = NDIlib_recv_create_v3(ref rc); } }
            }
            if (recv == IntPtr.Zero) return default;
            int got = 0, count = 0, changed = 0; long last = 0, t0 = 0, prev = 0; double gap = 0;
            while (DateTime.Now < end)
            {
                var v = new Video(); if (NDIlib_recv_capture_v2(recv, ref v, IntPtr.Zero, IntPtr.Zero, 1000) != 1) continue;
                long at = System.Diagnostics.Stopwatch.GetTimestamp(), hash = 17; for (int y = 4; y < v.Y; y += 9) for (int x = 3; x < v.X; x += 5) hash = hash * 31 + Marshal.ReadInt32(v.Data, y * v.Stride + x * 4);
                NDIlib_recv_free_video_v2(recv, ref v); if (++got == 10) ready(); if (got < 40) continue; // espera a animação começar
                if (t0 == 0) t0 = at; else { count++; if (hash != last) changed++; gap = Math.Max(gap, System.Diagnostics.Stopwatch.GetElapsedTime(prev, at).TotalMilliseconds); }
                last = hash; prev = at; double el = System.Diagnostics.Stopwatch.GetElapsedTime(t0, at).TotalSeconds; if (el >= seconds) return (count / el, changed / el, gap);
            }
            return default;
        }
        finally { if (recv != IntPtr.Zero) NDIlib_recv_destroy(recv); NDIlib_find_destroy(f); }
    }

    /// <summary>Recebe um quadro de uma fonte local. Usado só no teste.</summary>
    public static byte[] ReceiveOne(string contains, int skip, out int w, out int h)
    {
        Init(); w = h = 0;
        var fc = new FindCreate { Local = true }; var f = NDIlib_find_create_v2(ref fc); var recv = IntPtr.Zero;
        try
        {
            var end = DateTime.Now.AddSeconds(12);
            while (recv == IntPtr.Zero && DateTime.Now < end)
            {
                NDIlib_find_wait_for_sources(f, 500);
                var arr = NDIlib_find_get_current_sources(f, out var n);
                for (int i = 0; i < n; i++)
                {
                    var s = Marshal.PtrToStructure<Source>(arr + i * Marshal.SizeOf<Source>());
                    if (!(Marshal.PtrToStringUTF8(s.Name) ?? "").Contains(contains)) continue;
                    var rc = new RecvCreate { Src = s, Color = 0, Bandwidth = 100 }; recv = NDIlib_recv_create_v3(ref rc); break;
                }
            }
            if (recv == IntPtr.Zero) return null;
            while (DateTime.Now < end)
            {
                var v = new Video();
                if (NDIlib_recv_capture_v2(recv, ref v, IntPtr.Zero, IntPtr.Zero, 1000) != 1) continue;
                byte[] px = null;
                if (skip-- <= 0 && v.FourCC == BGRA) { w = v.X; h = v.Y; px = new byte[w * h * 4]; for (int y = 0; y < h; y++) Marshal.Copy(v.Data + y * v.Stride, px, y * w * 4, w * 4); }
                NDIlib_recv_free_video_v2(recv, ref v);
                if (px != null) return px;
            }
            return null;
        }
        finally { if (recv != IntPtr.Zero) NDIlib_recv_destroy(recv); NDIlib_find_destroy(f); }
    }
}
