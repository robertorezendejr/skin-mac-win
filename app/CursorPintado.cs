// Mac Skin CursorPintado: pinta também os cursores que os programas trazem de dentro deles (a cruz grossa das células
// do Excel, a cruz de preencher, a seta de largura de coluna...), que nenhuma configuração do Windows alcança.
// Quando o cursor da vez não é um dos cursores do sistema, o cursor de verdade é escondido (MagShowSystemCursor, a
// mesma função da Lupa) e uma janelinha em camadas, transparente a cliques, desenha a mesma figura na cor escolhida,
// sem o contorno preto, acompanhando o mouse pelo gancho de baixo nível. Voltou a um cursor do sistema: tudo volta.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Media;
using Microsoft.Win32;

namespace MacSkin
{
    static class CursorPintado
    {
        const uint WM_CLOSE = 0x0010, WM_TIMER = 0x0113, WM_APP_COR = 0x8001, WM_APP_TESTE = 0x8002;
        const int IdChecar = 1;

        static Thread thread;
        static IntPtr hwnd, gancho, dcMem;
        static readonly WndProc proc = Janela;
        static readonly HookProc procMouse = Mouse;
        static readonly HashSet<IntPtr> doSistema = new HashSet<IntPtr>();
        // cursor do programa (+ tamanho) -> figura já pintada
        static readonly Dictionary<long, Figura> cache = new Dictionary<long, Figura>();
        static volatile bool ativo; static Color cor;
        static bool escondido, mostrando;
        static Figura atual;
        static int baseTam = 32;
        // TESTE (bateria do mouse duplicado): 0 normal; 1 não pinta; 2 pinta sem esconder o cursor real;
        // 3 move só pelo UpdateLayeredWindow (sem SetWindowPos a cada movimento)
        static int modo;

        class Figura { public IntPtr Bmp; public int Lado, Hx, Hy; }

        static void Log(string m) { Comum.Log("dock.log", "cursor pintado: " + m); }

        public static void Iniciar(Color? c)
        {
            if (thread != null) return;
            if (c != null) { cor = c.Value; ativo = true; }
            var pronto = new ManualResetEvent(false);
            thread = new Thread(() => Laco(pronto)) { IsBackground = true, Name = "CursorPintado" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            pronto.WaitOne(3000);
        }

        public static void Parar()
        {
            if (hwnd != IntPtr.Zero) PostMessage(hwnd, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
            if (thread != null) thread.Join(1000);
            thread = null;
            if (escondido) { MagShowSystemCursor(true); escondido = false; }   // nunca deixar o mouse sumido
        }

        // nova cor (null = desligado, depois do "Original")
        public static void MudarCor(Color? c)
        {
            if (c != null) cor = c.Value;
            ativo = c != null;
            if (hwnd != IntPtr.Zero) PostMessage(hwnd, WM_APP_COR, IntPtr.Zero, IntPtr.Zero);
        }

        static void Laco(ManualResetEvent pronto)
        {
            try
            {
                try { SetThreadDpiAwarenessContext(new IntPtr(-4)); } catch { }   // pixels reais, como o gancho e o GetCursorInfo
                var wc = new WNDCLASS { lpfnWndProc = proc, hInstance = GetModuleHandle(null), lpszClassName = "MacSkinCursorPintado" };
                RegisterClass(ref wc);
                // WS_EX_LAYERED | TRANSPARENT (cliques passam) | TOOLWINDOW | TOPMOST | NOACTIVATE
                hwnd = CreateWindowEx(0x80000 | 0x20 | 0x80 | 0x8 | 0x8000000, wc.lpszClassName, "Mac Skin Cursor", 0x80000000, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, wc.hInstance, IntPtr.Zero);
                if (hwnd == IntPtr.Zero) { Log("janela não abriu: " + Marshal.GetLastWin32Error()); return; }
                if (!MagInitialize()) { Log("MagInitialize falhou"); DestroyWindow(hwnd); hwnd = IntPtr.Zero; return; }
                MagShowSystemCursor(true);   // se uma execução anterior caiu com o cursor escondido
                LerTamanho();
                IntPtr dc = GetDC(IntPtr.Zero); dcMem = CreateCompatibleDC(dc); ReleaseDC(IntPtr.Zero, dc);
                foreach (int id in new[] { 32512, 32513, 32514, 32515, 32516, 32631, 32640, 32641, 32642, 32643, 32644, 32645, 32646, 32648, 32649, 32650, 32651, 32671, 32672 })
                {
                    var h = LoadCursor(IntPtr.Zero, new IntPtr(id));
                    if (h != IntPtr.Zero) doSistema.Add(h);
                }
                gancho = SetWindowsHookEx(14 /* WH_MOUSE_LL */, procMouse, GetModuleHandle(null), 0);
                if (gancho == IntPtr.Zero) Log("gancho de mouse falhou: " + Marshal.GetLastWin32Error());
                SetTimer(hwnd, (IntPtr)IdChecar, 40, IntPtr.Zero);   // o cursor também muda sem o mouse andar
                try { Log("dpi: thread=" + Consciencia(GetThreadDpiAwarenessContext()) + " janela=" + Consciencia(GetWindowDpiAwarenessContext(hwnd))); } catch { }
                Log("pronto (" + doSistema.Count + " cursores do sistema; " + (ativo ? "ligado" : "desligado") + ")");
            }
            catch (Exception e) { Log("não iniciou: " + e); return; }
            finally { pronto.Set(); }

            MSG msg;
            while (GetMessage(out msg, IntPtr.Zero, 0, 0) > 0) { TranslateMessage(ref msg); DispatchMessage(ref msg); }
            if (gancho != IntPtr.Zero) UnhookWindowsHookEx(gancho);
            gancho = IntPtr.Zero;
            if (escondido) { MagShowSystemCursor(true); escondido = false; }
            LimparCache();
            MagUninitialize();
        }

        static IntPtr Janela(IntPtr h, uint m, IntPtr w, IntPtr l)
        {
            if (m == WM_TIMER) { Checar(int.MinValue, 0); return IntPtr.Zero; }
            if (m == WM_APP_COR) { LerTamanho(); LimparCache(); atual = null; Checar(int.MinValue, 0); return IntPtr.Zero; }
            if (m == WM_APP_TESTE)
            {
                modo = (int)w; Log("modo de teste " + modo);
                if (mostrando) { ShowWindow(hwnd, 0); mostrando = false; }
                if (escondido) { MagShowSystemCursor(true); escondido = false; }
                atual = null; Checar(int.MinValue, 0); return IntPtr.Zero;
            }
            if (m == WM_CLOSE) { KillTimer(h, (IntPtr)IdChecar); DestroyWindow(h); hwnd = IntPtr.Zero; PostQuitMessage(0); return IntPtr.Zero; }
            return DefWindowProc(h, m, w, l);
        }

        static IntPtr Mouse(int n, IntPtr w, IntPtr l)
        {
            if (n >= 0 && (int)w == 0x0200 /* WM_MOUSEMOVE */)
            {
                try { var p = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(l, typeof(MSLLHOOKSTRUCT)); Checar(p.x, p.y); } catch { }
            }
            return CallNextHookEx(gancho, n, w, l);
        }

        // x = int.MinValue: posição pelo GetCursorInfo (timer); senão a do gancho, que já é a nova.
        // Tudo aqui em pixels reais por monitor, forçado a cada chamada: o timer passa pela janela e o gancho não, e
        // o Windows pode rodar cada um num modo de DPI. Num modo "escalado" a posição vinha dividida pela escala da
        // tela principal (125%) e a cruz pulava entre o lugar certo e o errado: duas cruzes no Excel.
        static void Checar(int x, int y)
        {
            IntPtr antes = IntPtr.Zero;
            try { antes = SetThreadDpiAwarenessContext(new IntPtr(-4)); } catch { }
            try { ChecarPm(x, y, antes); }
            finally { if (antes != IntPtr.Zero) try { SetThreadDpiAwarenessContext(antes); } catch { } }
        }

        static void ChecarPm(int x, int y, IntPtr antes)
        {
            var ci = new CURSORINFO { cbSize = Marshal.SizeOf(typeof(CURSORINFO)) };
            if (!GetCursorInfo(ref ci)) return;
            if (x == int.MinValue) { x = ci.x; y = ci.y; }
            bool doPrograma = ativo && modo != 1 && (ci.flags & 1) != 0 && ci.hCursor != IntPtr.Zero && !doSistema.Contains(ci.hCursor);
            Figura f = doPrograma ? Pegar(ci.hCursor, x, y) : null;
            if (f == null)
            {
                if (mostrando) { ShowWindow(hwnd, 0); mostrando = false; Log("some em " + x + "," + y + " h=" + ci.hCursor + " flags=" + ci.flags); }
                if (escondido) { MagShowSystemCursor(true); escondido = false; }
                return;
            }
            if (f != atual) { Desenhar(f, x, y); atual = f; }
            else if (modo == 3 && mostrando) { var p = new POINT { X = x - f.Hx, Y = y - f.Hy }; UpdateLayeredWindow(hwnd, IntPtr.Zero, ref p, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero, 0); }
            else SetWindowPos(hwnd, new IntPtr(-1), x - f.Hx, y - f.Hy, 0, 0, 0x0001 | 0x0010 | 0x0040);   // NOSIZE | NOACTIVATE | SHOWWINDOW
            if (!mostrando) Log("aparece em " + x + "," + y + " h=" + ci.hCursor + " lado=" + f.Lado + " dpi da thread antes=" + Consciencia(antes));
            mostrando = true;
            if (!escondido && modo != 2) { MagShowSystemCursor(false); escondido = true; }
        }

        static string Consciencia(IntPtr ctx)
        {
            try { return ctx == IntPtr.Zero ? "?" : GetAwarenessFromDpiAwarenessContext(ctx).ToString(); } catch { return "?"; }
        }

        static void Desenhar(Figura f, int x, int y)
        {
            IntPtr velho = SelectObject(dcMem, f.Bmp);
            var dst = new POINT { X = x - f.Hx, Y = y - f.Hy }; var tam = new SIZE { cx = f.Lado, cy = f.Lado }; var src = new POINT();
            var blend = new BLENDFUNCTION { BlendOp = 0, SourceConstantAlpha = 255, AlphaFormat = 1 };
            UpdateLayeredWindow(hwnd, IntPtr.Zero, ref dst, ref tam, dcMem, ref src, 0, ref blend, 2 /* ULW_ALPHA */);
            SelectObject(dcMem, velho);
            SetWindowPos(hwnd, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0040);   // por cima de tudo, visível
        }

        // tamanho em que o Windows desenha o cursor no monitor do ponto: tamanho do ponteiro x escala do monitor
        static int Lado(int x, int y)
        {
            uint dx = 96, dy = 96;
            try { GetDpiForMonitor(MonitorFromPoint(new POINT { X = x, Y = y }, 2), 0, out dx, out dy); } catch { }
            return Math.Max(16, (int)Math.Round(baseTam * dx / 96.0));
        }

        static void LerTamanho()
        {
            try { using (var k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Cursors")) { var v = k == null ? null : k.GetValue("CursorBaseSize"); baseTam = v is int ? (int)v : 32; } } catch { }
        }

        static Figura Pegar(IntPtr h, int x, int y)
        {
            int lado = Lado(x, y);
            long chave = (h.ToInt64() << 12) ^ lado;
            Figura f;
            if (cache.TryGetValue(chave, out f)) return f;
            f = Pintar(h, lado);
            if (cache.Count > 64) LimparCache();
            cache[chave] = f;   // null também fica guardado: não tenta de novo a cada movimento
            return f;
        }

        static void LimparCache()
        {
            foreach (var f in cache.Values) if (f != null) DeleteObject(f.Bmp);
            cache.Clear();
        }

        // desenha o cursor do programa sobre preto e sobre branco: dali saem o alfa e o brilho de cada pixel (serve para
        // cursores coloridos e para os antigos de 2 cores, inclusive os pixels que invertem a tela)
        static Figura Pintar(IntPtr h, int lado)
        {
            ICONINFO ii;
            if (!GetIconInfo(h, out ii)) return null;
            int larg = 32;
            try
            {
                BITMAP bm;
                if (GetObject(ii.hbmMask, Marshal.SizeOf(typeof(BITMAP)), out bm) != 0) larg = bm.bmWidth;
            }
            finally { if (ii.hbmMask != IntPtr.Zero) DeleteObject(ii.hbmMask); if (ii.hbmColor != IntPtr.Zero) DeleteObject(ii.hbmColor); }
            var preto = Renderizar(h, lado, 0xFF000000u); var branco = Renderizar(h, lado, 0xFFFFFFFFu);
            if (preto == null || branco == null) return null;

            var bi = new BITMAPINFOHEADER { biSize = 40, biWidth = lado, biHeight = -lado, biPlanes = 1, biBitCount = 32 };
            IntPtr bits; IntPtr bmp = CreateDIBSection(IntPtr.Zero, ref bi, 0, out bits, IntPtr.Zero, 0);
            if (bmp == IntPtr.Zero) return null;
            int n = lado * lado;
            var alfas = new double[n]; var claros = new double[n]; int nClaro = 0, nEscuro = 0;
            for (int j = 0; j < n; j++)
            {
                int i = j * 4;
                double a = 0, brilho = 0;
                for (int k = 0; k < 3; k++) a += 1 - (branco[i + k] - preto[i + k]) / 255.0;
                a /= 3;
                if (a > 1.2) { a = 1; brilho = 255; }   // pixel que inverte a tela: conta como claro
                else if (a > 0.01) { a = Math.Min(1, a); brilho = Math.Max(preto[i], Math.Max(preto[i + 1], preto[i + 2])) / a; }
                else a = 0;
                alfas[j] = a; claros[j] = Math.Min(1, Math.Max(0, (brilho - 60) / 150.0));
                if (a > 0.5) { if (claros[j] > 0.5) nClaro++; else nEscuro++; }
            }
            // a cor que ocupa mais área é a figura (vira a cor escolhida); a outra é o contorno e some.
            // Os cursores do Windows são brancos com contorno preto; muitos do Excel, pretos com contorno branco.
            bool figuraEscura = nEscuro > nClaro;
            var px = new byte[n * 4]; bool algum = false;
            for (int j = 0; j < n; j++)
            {
                int i = j * 4;
                double fator = figuraEscura ? 1 - claros[j] : claros[j];
                int alfa = (int)Math.Round(255 * alfas[j] * fator);
                if (alfa > 0) algum = true;
                px[i] = (byte)(cor.B * alfa / 255); px[i + 1] = (byte)(cor.G * alfa / 255); px[i + 2] = (byte)(cor.R * alfa / 255); px[i + 3] = (byte)alfa;   // pré-multiplicado
            }
            if (!algum) { DeleteObject(bmp); return null; }   // cursor todo escuro ou vazio: deixa o original
            Marshal.Copy(px, 0, bits, px.Length);
            double esc = lado / (double)larg;
            return new Figura { Bmp = bmp, Lado = lado, Hx = (int)Math.Round(ii.xHotspot * esc), Hy = (int)Math.Round(ii.yHotspot * esc) };
        }

        static byte[] Renderizar(IntPtr h, int lado, uint fundo)
        {
            var bi = new BITMAPINFOHEADER { biSize = 40, biWidth = lado, biHeight = -lado, biPlanes = 1, biBitCount = 32 };
            IntPtr bits; IntPtr bmp = CreateDIBSection(IntPtr.Zero, ref bi, 0, out bits, IntPtr.Zero, 0);
            if (bmp == IntPtr.Zero) return null;
            try
            {
                var px = new int[lado * lado];
                for (int i = 0; i < px.Length; i++) px[i] = unchecked((int)fundo);
                Marshal.Copy(px, 0, bits, px.Length);
                IntPtr velho = SelectObject(dcMem, bmp);
                DrawIconEx(dcMem, 0, 0, h, lado, lado, 0, IntPtr.Zero, 3 /* DI_NORMAL */);
                GdiFlush();
                SelectObject(dcMem, velho);
                var r = new byte[lado * lado * 4];
                Marshal.Copy(bits, r, 0, r.Length);
                return r;
            }
            finally { DeleteObject(bmp); }
        }

        // ---------- Win32 ----------
        delegate IntPtr WndProc(IntPtr h, uint m, IntPtr w, IntPtr l);
        delegate IntPtr HookProc(int n, IntPtr w, IntPtr l);
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WNDCLASS { public uint style; public WndProc lpfnWndProc; public int cbClsExtra, cbWndExtra; public IntPtr hInstance, hIcon, hCursor, hbrBackground; public string lpszMenuName, lpszClassName; }
        [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr hwnd; public uint message; public IntPtr wParam, lParam; public uint time; public int x, y; }
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct SIZE { public int cx, cy; }
        [StructLayout(LayoutKind.Sequential)] struct MSLLHOOKSTRUCT { public int x, y; public uint mouseData, flags, time; public IntPtr extra; }
        [StructLayout(LayoutKind.Sequential)] struct CURSORINFO { public int cbSize, flags; public IntPtr hCursor; public int x, y; }
        [StructLayout(LayoutKind.Sequential)] struct ICONINFO { public bool fIcon; public int xHotspot, yHotspot; public IntPtr hbmMask, hbmColor; }
        [StructLayout(LayoutKind.Sequential)] struct BITMAP { public int bmType, bmWidth, bmHeight, bmWidthBytes; public ushort bmPlanes, bmBitsPixel; public IntPtr bmBits; }
        [StructLayout(LayoutKind.Sequential)] struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
        [StructLayout(LayoutKind.Sequential)]
        struct BITMAPINFOHEADER { public uint biSize; public int biWidth, biHeight; public ushort biPlanes, biBitCount; public uint biCompression, biSizeImage; public int biXPelsPerMeter, biYPelsPerMeter; public uint biClrUsed, biClrImportant; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern ushort RegisterClass(ref WNDCLASS wc);
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateWindowEx(uint ex, string cls, string nome, uint estilo, int x, int y, int w, int h, IntPtr pai, IntPtr menu, IntPtr inst, IntPtr p);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr DefWindowProc(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern int GetMessage(out MSG m, IntPtr h, uint de, uint ate);
        [DllImport("user32.dll")] static extern bool TranslateMessage(ref MSG m);
        [DllImport("user32.dll")] static extern IntPtr DispatchMessage(ref MSG m);
        [DllImport("user32.dll")] static extern void PostQuitMessage(int c);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern IntPtr SetTimer(IntPtr h, IntPtr id, uint ms, IntPtr f);
        [DllImport("user32.dll")] static extern bool KillTimer(IntPtr h, IntPtr id);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int c);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr depois, int x, int y, int w, int hh, uint f);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr c);
        [DllImport("user32.dll")] static extern IntPtr GetThreadDpiAwarenessContext();
        [DllImport("user32.dll")] static extern IntPtr GetWindowDpiAwarenessContext(IntPtr h);
        [DllImport("user32.dll")] static extern int GetAwarenessFromDpiAwarenessContext(IntPtr c);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dcDst, ref POINT dst, ref SIZE tam, IntPtr dcSrc, ref POINT src, uint chave, ref BLENDFUNCTION b, uint flags);
        [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dcDst, ref POINT dst, IntPtr tam, IntPtr dcSrc, IntPtr src, uint chave, IntPtr b, uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int id, HookProc f, IntPtr mod, uint tid);
        [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int n, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CURSORINFO c);
        [DllImport("user32.dll")] static extern IntPtr LoadCursor(IntPtr inst, IntPtr id);
        [DllImport("user32.dll")] static extern bool GetIconInfo(IntPtr h, out ICONINFO ii);
        [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr dc, int x, int y, IntPtr h, int w, int hh, int passo, IntPtr fundo, int flags);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(POINT p, uint flags);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr mon, int tipo, out uint dx, out uint dy);
        [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string n);
        [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bi, uint uso, out IntPtr bits, IntPtr secao, uint ofs);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] static extern int GetObject(IntPtr h, int n, out BITMAP b);
        [DllImport("gdi32.dll")] static extern bool GdiFlush();
        [DllImport("magnification.dll")] static extern bool MagInitialize();
        [DllImport("magnification.dll")] static extern bool MagUninitialize();
        [DllImport("magnification.dll")] static extern bool MagShowSystemCursor(bool mostrar);
    }
}
