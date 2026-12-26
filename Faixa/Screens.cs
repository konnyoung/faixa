using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Faixa;

/// <summary>Um monitor ligado ao computador. Id é o encaixe físico e continua o mesmo depois de desligar e ligar; Device ("\\.\DISPLAY2") pode mudar.</summary>
public record Screen(string Id, string Device, string Name, int X, int Y, int W, int H, double Hz, bool Interlaced, bool Primary)
{
    public string Label => $"{Device.Replace(@"\\.\DISPLAY", "")}: {Name}, {W}×{H}{(Interlaced ? "i" : "")}, {Hz:0.##} Hz";

    [StructLayout(LayoutKind.Sequential)] internal struct Rect { public int L, T, R, B; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct Info { public int Size; public Rect Area, Work; public int Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Adapter { public int Size; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Text; public int Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Id, Key; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Mode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device; public short Spec, Driver, Size, Extra; public int Fields, X, Y, Orientation, Fixed; public short Color, Duplex, YRes, TT, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Form; public short LogPixels; public int Bits, W, H, Flags, Hz, A, B, C, D, E, F, G, I;
    }
    delegate bool EachMonitor(IntPtr monitor, IntPtr dc, ref Rect r, IntPtr p);
    [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, EachMonitor f, IntPtr p);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")] static extern bool GetMonitorInfo(IntPtr m, ref Info i);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "EnumDisplayDevicesW")] static extern bool EnumDisplayDevices(string device, uint n, ref Adapter a, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "EnumDisplaySettingsW")] static extern bool EnumDisplaySettings(string device, int mode, ref Mode m);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr w, int flags);
    [DllImport("user32.dll")] internal static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
    /// <summary>Medidas em pontos reais do monitor, sem a escala do Windows.</summary>
    internal static readonly IntPtr RealPixels = new(-4);

    /// <summary>Os monitores de agora; trocado no teste.</summary>
    public static Func<List<Screen>> All = Read;
    static List<Screen> Read()
    {
        var was = SetThreadDpiAwarenessContext(RealPixels); var l = new List<Screen>();
        try
        {
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr h, IntPtr _, ref Rect _, IntPtr _) =>
            {
                var i = new Info { Size = Marshal.SizeOf<Info>() }; if (!GetMonitorInfo(h, ref i)) return true;
                var a = new Adapter { Size = Marshal.SizeOf<Adapter>() }; bool known = EnumDisplayDevices(i.Device, 0, ref a, 1); // 1: Id completo, com o encaixe
                var m = new Mode { Size = (short)Marshal.SizeOf<Mode>() }; EnumDisplaySettings(i.Device, -1, ref m);
                double hz = m.Hz is 23 or 29 or 47 or 59 or 119 ? (m.Hz + 1) * 1000 / 1001.0 : m.Hz; // o Windows corta 59,94 para 59
                l.Add(new(known && a.Id != "" ? a.Id : i.Device, i.Device, (known ? Edid(a.Id) : null) ?? "HDMI", i.Area.L, i.Area.T, i.Area.R - i.Area.L, i.Area.B - i.Area.T, hz, (m.Flags & 2) != 0, (i.Flags & 1) != 0)); return true;
            }, IntPtr.Zero);
        }
        finally { if (was != IntPtr.Zero) SetThreadDpiAwarenessContext(was); }
        return l.OrderBy(s => s.Device.Length).ThenBy(s => s.Device, StringComparer.Ordinal).ToList();
    }
    /// <summary>Nome que o próprio aparelho informa: o Windows só diria "Monitor PnP genérico".</summary>
    static string Edid(string id)
    {
        var p = id.Split('#'); if (p.Length < 3) return null;
        try { using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Enum\DISPLAY\{p[1]}\{p[2]}\Device Parameters"); return k?.GetValue("EDID") is byte[] b ? NameIn(b) ?? p[1] : p[1]; }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException) { return p[1]; }
    }
    internal static string NameIn(byte[] edid)
    {
        for (int i = 54; i + 18 <= Math.Min(edid.Length, 126); i += 18) if (edid[i] == 0 && edid[i + 1] == 0 && edid[i + 3] == 0xFC) { var s = Encoding.ASCII.GetString(edid, i + 5, 13).Split('\n')[0].Trim(); if (s != "") return s; }
        return null;
    }
    public static string DeviceOf(IntPtr window) { var i = new Info { Size = Marshal.SizeOf<Info>() }; return GetMonitorInfo(MonitorFromWindow(window, 2), ref i) ? i.Device : null; }
}

/// <summary>Janela sem borda que cobre um monitor e troca de imagem junto com ele, sem rasgar. Nasce, trabalha e termina na mesma thread.</summary>
sealed unsafe class ScreenWindow : IDisposable
{
    public readonly Screen At; readonly int pw, ph; IntPtr hwnd, output, device, context, swap, done;
    /// <summary>O Windows avisou que os monitores mudaram.</summary>
    [ThreadStatic] public static bool Changed;

    delegate IntPtr WndProc(IntPtr h, uint m, IntPtr w, IntPtr l);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct WndClass { public int Size, Style; public IntPtr Proc; public int A, B; public IntPtr Instance, Icon, Cursor, Back; public string Menu, Name; public IntPtr Small; }
    [StructLayout(LayoutKind.Sequential)] struct Msg { public IntPtr H; public uint M; public IntPtr W, L; public uint T; public int X, Y, P; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "RegisterClassExW")] static extern ushort RegisterClassEx(ref WndClass c);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateWindowExW", SetLastError = true)] static extern IntPtr CreateWindowEx(uint ex, string cls, string name, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr p);
    [DllImport("user32.dll", EntryPoint = "DefWindowProcW")] static extern IntPtr DefWindowProc(IntPtr h, uint m, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int how);
    [DllImport("user32.dll")] static extern IntPtr SetCursor(IntPtr c);
    [DllImport("user32.dll", EntryPoint = "PeekMessageW")] static extern bool PeekMessage(out Msg m, IntPtr h, uint a, uint b, uint remove);
    [DllImport("user32.dll", EntryPoint = "DispatchMessageW")] static extern IntPtr DispatchMessage(ref Msg m);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetModuleHandleW")] static extern IntPtr GetModuleHandle(string n);
    [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(in Guid id, out IntPtr f);
    [DllImport("d3d11.dll")] static extern int D3D11CreateDevice(IntPtr adapter, int type, IntPtr sw, uint flags, IntPtr levels, uint n, uint sdk, out IntPtr dev, out int level, out IntPtr ctx);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct OutputInfo { [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device; public Screen.Rect Area; public int Attached, Rotation; public IntPtr Monitor; }
    [StructLayout(LayoutKind.Sequential)] struct SwapInfo { public int W, H, Format, Stereo, Samples, Quality, Usage, Buffers, Scaling, Effect, Alpha, Flags; }
    [StructLayout(LayoutKind.Sequential)] struct TexInfo { public int W, H, Mips, Array, Format, Samples, Quality, Usage, Bind, Cpu, Misc; }
    [StructLayout(LayoutKind.Sequential)] struct Mapped { public IntPtr Data; public int Pitch, Depth; }
    static readonly Guid Factory2 = new("50c83a1c-e072-4c48-87b0-3630fa36a6d0"), Texture2D = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c"), Device1 = new("77db970f-6276-48ba-ba28-070143b4392c");
    const int Bgra8 = 87;

    // As interfaces do Direct3D são tabelas de funções; o número é a posição de cada uma, fixada pelo Windows.
    static void* Fn(IntPtr o, int n) => (*(void***)o)[n];
    static void Free(ref IntPtr o) { if (o != IntPtr.Zero) ((delegate* unmanaged<IntPtr, uint>)Fn(o, 2))(o); o = IntPtr.Zero; }
    static void Ok(int hr, string what) { if (hr < 0) throw new InvalidOperationException(TrF($"A placa de vídeo recusou a saída para o monitor ({what}, 0x{hr:X8}).")); }

    static readonly WndProc proc = Proc; static readonly Lazy<string> cls = new(() =>
    {
        var c = new WndClass { Size = Marshal.SizeOf<WndClass>(), Proc = Marshal.GetFunctionPointerForDelegate(proc), Instance = GetModuleHandle(null), Name = "FaixaMonitor" }; RegisterClassEx(ref c); return c.Name;
    });
    static IntPtr Proc(IntPtr h, uint m, IntPtr w, IntPtr l)
    {
        switch (m)
        {
            case 0x7E: Changed = true; break; // WM_DISPLAYCHANGE
            case 0x20: SetCursor(IntPtr.Zero); return 1; // o mouse nunca aparece no ar
            case 0x21: return 3; // clicar não traz a janela para a frente
            case 0x10: return 0; // Alt+F4 não tira do ar
            // Monitor desligado: o Windows levaria a janela para cima da tela de quem opera.
            case 0x46: *(uint*)(l + 2 * IntPtr.Size + 16) |= 3; return 0;
        }
        return DefWindowProc(h, m, w, l);
    }
    public static void Pump() { while (PeekMessage(out var m, IntPtr.Zero, 0, 0, 1)) DispatchMessage(ref m); }

    /// <param name="w">Tamanho da imagem; o monitor a estica se tiver outro.</param>
    public ScreenWindow(Screen s, int w, int h)
    {
        At = s; pw = w; ph = h; IntPtr factory = default, adapter = default, d1 = default;
        try
        {
            Ok(CreateDXGIFactory1(Factory2, out factory), "DXGI");
            var raw = stackalloc byte[Marshal.SizeOf<OutputInfo>()]; // nome e posição de cada saída
            for (uint a = 0; output == IntPtr.Zero && ((delegate* unmanaged<IntPtr, uint, IntPtr*, int>)Fn(factory, 12))(factory, a, &adapter) >= 0; a++)
            {
                IntPtr o; for (uint i = 0; output == IntPtr.Zero && ((delegate* unmanaged<IntPtr, uint, IntPtr*, int>)Fn(adapter, 7))(adapter, i, &o) >= 0; i++)
                {
                    ((delegate* unmanaged<IntPtr, void*, int>)Fn(o, 7))(o, raw);
                    if (Marshal.PtrToStructure<OutputInfo>((IntPtr)raw).Device == s.Device) output = o; else Free(ref o);
                }
                if (output == IntPtr.Zero) Free(ref adapter);
            }
            if (output == IntPtr.Zero) throw new InvalidOperationException(Tr("A placa de vídeo não encontrou esse monitor."));
            Ok(D3D11CreateDevice(adapter, 0, default, 0x20, default, 0, 7, out device, out _, out context), "D3D11");
            fixed (Guid* id = &Device1) if (((delegate* unmanaged<IntPtr, Guid*, IntPtr*, int>)Fn(device, 0))(device, id, &d1) >= 0) ((delegate* unmanaged<IntPtr, uint, int>)Fn(d1, 12))(d1, 1); // nunca mais de um quadro na fila
            hwnd = CreateWindowEx(0x08000088, cls.Value, "Faixa HDMI", 0x80000000, s.X, s.Y, s.W, s.H, default, default, GetModuleHandle(null), default); // na frente, fora da barra de tarefas, sem foco
            if (hwnd == IntPtr.Zero) throw new InvalidOperationException(Tr("O Windows não abriu a janela da saída."));
            var c = new SwapInfo { W = w, H = h, Format = Bgra8, Samples = 1, Usage = 0x20, Buffers = 3, Effect = 3, Alpha = 3 }; IntPtr sw;
            Ok(((delegate* unmanaged<IntPtr, IntPtr, IntPtr, SwapInfo*, void*, IntPtr, IntPtr*, int>)Fn(factory, 15))(factory, device, hwnd, &c, null, default, &sw), "swap"); swap = sw; long q = 0; IntPtr ev; Ok(((delegate* unmanaged<IntPtr, void*, IntPtr*, int>)Fn(device, 24))(device, &q, &ev), "query"); done = ev;
            ShowWindow(hwnd, 4);
        }
        catch { Dispose(); throw; }
        finally { Free(ref d1); Free(ref adapter); Free(ref factory); }
    }

    /// <summary>Espera o monitor terminar a varredura.</summary>
    public bool WaitBlank() => ((delegate* unmanaged<IntPtr, int>)Fn(output, 10))(output) >= 0;

    IntPtr Back() { IntPtr t; fixed (Guid* id = &Texture2D) Ok(((delegate* unmanaged<IntPtr, uint, Guid*, IntPtr*, int>)Fn(swap, 9))(swap, 0, id, &t), "buffer"); return t; }
    /// <summary>Copia a imagem para a placa. Só aparece com Present.</summary>
    public void Load(byte[] px)
    {
        var t = Back(); fixed (byte* p = px) ((delegate* unmanaged<IntPtr, IntPtr, uint, void*, void*, uint, uint, void>)Fn(context, 48))(context, t, 0, null, p, (uint)pw * 4, 0); Free(ref t); ((delegate* unmanaged<IntPtr, IntPtr, void>)Fn(context, 28))(context, done); Copied();
    }
    /// <summary>Se a placa já terminou a cópia. Mostrar antes disso faria um cabo aparecer um quadro depois do outro.</summary>
    public bool Copied() { int ok; return ((delegate* unmanaged<IntPtr, IntPtr, void*, uint, uint, int>)Fn(context, 29))(context, done, &ok, 4, 0) != 1; }
    /// <summary>Mostra na próxima varredura.</summary>
    public void Present() => Ok(((delegate* unmanaged<IntPtr, uint, uint, int>)Fn(swap, 8))(swap, 0, 0), "Present");
    /// <summary>O que está na placa, para o teste.</summary>
    public byte[] ReadBack()
    {
        var t = Back(); IntPtr copy = default; var d = new TexInfo { W = pw, H = ph, Mips = 1, Array = 1, Format = Bgra8, Samples = 1, Usage = 3, Cpu = 0x20000 }; var r = new byte[pw * ph * 4];
        try
        {
            Ok(((delegate* unmanaged<IntPtr, TexInfo*, void*, IntPtr*, int>)Fn(device, 5))(device, &d, null, &copy), "cópia"); ((delegate* unmanaged<IntPtr, IntPtr, IntPtr, void>)Fn(context, 47))(context, copy, t);
            Mapped m; Ok(((delegate* unmanaged<IntPtr, IntPtr, uint, int, uint, Mapped*, int>)Fn(context, 14))(context, copy, 0, 1, 0, &m), "leitura");
            for (int y = 0; y < ph; y++) Marshal.Copy(m.Data + y * m.Pitch, r, y * pw * 4, pw * 4); ((delegate* unmanaged<IntPtr, IntPtr, uint, void>)Fn(context, 15))(context, copy, 0); return r;
        }
        finally { Free(ref copy); Free(ref t); }
    }
    public void Dispose() { Free(ref done); Free(ref swap); Free(ref context); Free(ref device); Free(ref output); if (hwnd != IntPtr.Zero) DestroyWindow(hwnd); hwnd = IntPtr.Zero; }
}
