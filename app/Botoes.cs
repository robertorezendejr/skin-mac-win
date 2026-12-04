// Mac Skin: ao passar o mouse, minimizar fica com fundo amarelo e maximizar com fundo verde
// (o fechar já fica vermelho no Windows), cobrindo o botão inteiro como o vermelho.
// Camada transparente que deixa o clique passar: os botões continuam do Windows.
// Os botões vêm do UI Automation (Edge, Office, Electron) ou, se não aparecerem lá, da área que o
// Windows informa (Explorador de Arquivos e apps clássicos). A busca roda fora da thread da tela.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace MacSkin
{
    class Botoes
    {
        class Botao { public int Tipo; public double DxDireita, DyTopo, L, A; }   // Tipo 0 = minimizar, 1 = maximizar

        static readonly Brush[] Cores = { Comum.Cor("#FEBC2E"), Comum.Cor("#28C840") };   // amarelo e verde do macOS
        static readonly Geometry Minimizar = Geometry.Parse("M0,5 L10,5");
        static readonly Geometry Maximizar = Geometry.Parse("M0.5,0.5 H9.5 V9.5 H0.5 Z");
        static readonly Geometry Restaurar = Geometry.Parse("M2.5,0.5 H9.5 V7.5 M0.5,2.5 H7.5 V9.5 H0.5 Z");

        public Window Janela;
        Grid fundo; Path desenho;
        IntPtr eu;
        bool visivel;
        // medições prontas e em andamento, por janela + tamanho
        readonly Dictionary<string, Botao[]> medidas = new Dictionary<string, Botao[]>();
        readonly HashSet<string> medindo = new HashSet<string>();

        static void Log(string m) { Comum.Log("botoes.log", m); }

        public Botoes()
        {
            Janela = new Window
            {
                Title = "Mac Skin Botoes", WindowStyle = WindowStyle.None, AllowsTransparency = true, ResizeMode = ResizeMode.NoResize,
                Background = Brushes.Transparent, Topmost = true, ShowInTaskbar = false, ShowActivated = false,
                Left = -10000, Top = -10000, Width = 10, Height = 10
            };
            fundo = new Grid();
            desenho = new Path { Width = 10, Height = 10, Stretch = Stretch.None, StrokeThickness = 1, Stroke = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            fundo.Children.Add(desenho);
            Janela.Content = fundo;
            Janela.SourceInitialized += delegate
            {
                eu = new WindowInteropHelper(Janela).Handle;
                Win32.Estilo(eu, Win32.EX_TOOL | Win32.EX_TRANSPARENT | Win32.EX_NOACTIVATE);   // fora do Alt+Tab, clique passa, sem foco
            };
            // 30 ms com o mouse andando; parado há mais de 2 s, 150 ms (menos despertares do processador, sem atraso
            // perceptível: o primeiro movimento já volta para 30 ms)
            timer = new DispatcherTimer { Interval = Rapido };
            timer.Tick += delegate { Verificar(); }; timer.Start();
        }

        public void Mostrar() { Janela.Show(); Esconder(); Log("botões abertos"); }

        void Esconder() { if (visivel || Janela.IsVisible) { Janela.Visibility = Visibility.Hidden; visivel = false; } }

        Win32.POINT ultimo = new Win32.POINT { X = int.MinValue };
        DispatcherTimer timer; int parado;
        static readonly TimeSpan Rapido = TimeSpan.FromMilliseconds(30), Lento = TimeSpan.FromMilliseconds(150);   // onde o mouse estava na última checagem

        void Verificar()
        {
            try
            {
                Win32.POINT p; Win32.GetCursorPos(out p);
                // mouse parado com os botões escondidos: nada mudou (a medição de uma janela nova zera ultimo)
                if (!visivel && p.X == ultimo.X && p.Y == ultimo.Y)
                {
                    if (++parado == 66 && timer.Interval != Lento) timer.Interval = Lento;
                    return;
                }
                parado = 0;
                if (timer.Interval != Rapido) timer.Interval = Rapido;
                ultimo = p;
                IntPtr h = Win32.GetAncestor(Win32.WindowFromPoint(p), 2);
                if (h == IntPtr.Zero || h == eu) { Esconder(); return; }
                Win32.RECT r; Win32.GetWindowRect(h, out r);
                // só trabalha com o mouse no canto de cima à direita da janela (o resto do tempo, quase nada)
                if (p.Y > r.T + 80 || p.X < r.R - 260) { Esconder(); return; }
                string c = Win32.Classe(h);
                if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || Win32.Titulo(h).StartsWith("Mac Skin")) { Esconder(); return; }
                if (DoMacSkin(h)) { Esconder(); return; }   // o Finder próprio já tem os botões com as cores do macOS

                string chave = h.ToInt64() + ":" + (r.R - r.L) + "x" + (r.B - r.T) + ":" + Win32.IsZoomed(h);
                Botao[] bts;
                if (!medidas.TryGetValue(chave, out bts))
                {
                    if (!medindo.Contains(chave))
                    {
                        medindo.Add(chave);
                        var rr = r;
                        ThreadPool.QueueUserWorkItem(delegate
                        {
                            var m = Medir(h, rr);
                            Janela.Dispatcher.BeginInvoke(new Action(() =>
                            {
                                medindo.Remove(chave);
                                ultimo.X = int.MinValue;   // mouse parado em cima da janela: reavalia já com a medida pronta
                                if (medidas.Count > 300) medidas.Clear();   // janelas fechadas ao longo do dia
                                medidas[chave] = m;
                            }));
                        });
                    }
                    Esconder(); return;
                }
                if (bts == null) { Esconder(); return; }

                Botao sob = null; double bx = 0, by = 0;
                foreach (var b in bts)
                {
                    double x = r.R - b.DxDireita, y = r.T + b.DyTopo;
                    if (p.X >= x && p.X < x + b.L && p.Y >= y && p.Y < y + b.A) { sob = b; bx = x; by = y; }
                }
                if (sob == null) { Esconder(); return; }
                fundo.Background = Cores[sob.Tipo];
                desenho.Data = sob.Tipo == 0 ? Minimizar : Win32.IsZoomed(h) ? Restaurar : Maximizar;
                Win32.MoverNoTopo(eu, (int)bx, (int)by, (int)sob.L, (int)sob.A);
                if (!visivel) { Janela.Visibility = Visibility.Visible; visivel = true; }
            }
            catch (Exception e) { Log("erro: " + e.Message); }
        }

        // janelas do próprio MacSkin (Finder roda em outro processo, com --finder): pid -> é nosso?
        readonly Dictionary<uint, bool> nossos = new Dictionary<uint, bool>();
        bool DoMacSkin(IntPtr h)
        {
            uint pid = Win32.Pid(h); bool nosso;
            if (!nossos.TryGetValue(pid, out nosso))
            {
                try { nosso = System.Diagnostics.Process.GetProcessById((int)pid).ProcessName.Equals("MacSkin", StringComparison.OrdinalIgnoreCase); }
                catch { nosso = false; }
                if (nossos.Count > 300) nossos.Clear();
                nossos[pid] = nosso;
            }
            return nosso;
        }

        // ---------- achar os botões (fora da thread da tela) ----------
        static Botao[] Medir(IntPtr h, Win32.RECT r)
        {
            try { return MedirUia(h, r) ?? (MedirBarraPropria(h, r) ?? MedirDwm(h, r)); }
            catch (Exception e) { Log("medir: " + e.Message); return null; }
        }

        // apps que desenham a própria barra de título e não expõem os botões no UI Automation: a área que o Windows
        // informa fica acima e à esquerda dos botões de verdade. A posição e o passo vêm dos desenhos (—, ▢, ✕) na
        // barra; o resto foi medido pixel a pixel contra o hover do próprio app (125%, 2026-11-30):
        //   Acrobat: botão 48x32 (60x40 px), 1 px de vão, desenho 1 px à esquerda do centro, 1 px abaixo do topo
        //            quando restaurada (borda fina), altura fixa (a barra tem 3 px a mais).
        //   Teams:   botão = passo dos desenhos (57 px), sem vão, desenho no centro, altura = barra + 1 (a linha de baixo).
        class Barra { public double L, A; public int Vao, AltExtra; public double Desvio; public bool AlturaFixa, BordaRestaurada, ExigeMedida; }
        static readonly Dictionary<string, Barra> BarrasProprias = new Dictionary<string, Barra>
        {
            { "TeamsWebView", new Barra { L = 46, A = 50, AltExtra = 1, ExigeMedida = true } },   // Teams novo (a reunião tem a barra mais baixa;
            //   a reunião compacta tem outros botões, sem o fechar: sem medida, não pinta nada)
            { "AcrobatSDIWindow", new Barra { L = 48, A = 32, Vao = 1, Desvio = 1, AlturaFixa = true, BordaRestaurada = true } },   // Acrobat / Reader
        };
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr h);
        static Botao[] MedirBarraPropria(IntPtr h, Win32.RECT r)
        {
            Barra t;
            if (!BarrasProprias.TryGetValue(Win32.Classe(h), out t)) return null;
            uint dpi = 96; try { dpi = GetDpiForWindow(h); } catch { }
            double e = (dpi == 0 ? 96 : dpi) / 96.0, p = Math.Round(t.L * e) + t.Vao, a = Math.Round(t.A * e);
            var v = Win32.Visivel(h);
            double topo = v.T + (t.BordaRestaurada && !Win32.IsZoomed(h) ? 1 : 0);
            double meio = v.R - 1.5 * p;   // centro do maximizar (x de tela, em pixels inteiros: o centro do pixel é +0,5)
            var m = MedirNaTela(h, r, v, e);
            if (m != null)
            {
                if (!t.AlturaFixa) a = m[0] + t.AltExtra;
                if (m.Length > 1) { p = m[1]; meio = m[2] + t.Desvio; }
            }
            if (t.ExigeMedida && (m == null || m.Length < 2)) return null;
            if (m == null) Log(Win32.Classe(h) + ": barra não medida, usando a tabela");
            double l = p - t.Vao;
            // botão i centrado em meio + (i - 1) * p: ocupa os pixels [x, x + l)
            return new[] { 0, 1 }.Select(i =>
            {
                double x = Math.Round(meio + (i - 1) * p - (l - 1) / 2.0);
                return new Botao { Tipo = i, DxDireita = r.R - x, DyTopo = topo - r.T, L = l, A = a };
            }).ToArray();
        }

        // fotografa o alto da janela uma vez por tamanho (fora da thread da tela) e devolve {altura da barra} ou
        // {altura, passo entre os desenhos, x de tela do centro do desenho do maximizar (média dos três, alinhada ao passo)}
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
        static double[] MedirNaTela(IntPtr h, Win32.RECT r, Win32.RECT v, double e)
        {
            try
            {
                int topo = v.T - r.T, max = (int)(90 * e), larg = r.R - r.L;
                if (topo < 0 || larg < 200 || r.B - r.T <= topo + max) return null;
                using (var bmp = new System.Drawing.Bitmap(larg, topo + max))
                {
                    using (var g = System.Drawing.Graphics.FromImage(bmp))
                    {
                        IntPtr dc = g.GetHdc();
                        try { if (!PrintWindow(h, dc, 2)) return null; }   // 2 = PW_RENDERFULLCONTENT (apps com DirectComposition)
                        finally { g.ReleaseHdc(dc); }
                    }
                    // altura: desce pela coluna logo dentro da borda direita (canto do fechar, sem desenho) até a cor mudar
                    int xa = v.R - 3 - r.L, alt = 0;
                    var c0 = bmp.GetPixel(xa, topo + 2);
                    for (int y = topo + 3; y < topo + max; y++)
                    {
                        var c = bmp.GetPixel(xa, y);
                        if (Math.Abs(c.R - c0.R) + Math.Abs(c.G - c0.G) + Math.Abs(c.B - c0.B) > 18) { alt = y - topo; break; }
                    }
                    if (alt < 20 * e) return null;   // a janela de reunião do Teams tem a barra mais baixa que a principal

                    // desenhos: colunas com contraste vertical forte dentro da barra (o fundo de hover é liso, não conta)
                    int y0 = topo + 3, y1 = topo + alt - 3, xIni = Math.Max(0, v.R - r.L - (int)(4 * 70 * e)), xFim = v.R - r.L - 1;
                    var grupos = new List<int[]>();   // [início, fim] em x da imagem
                    for (int x = xIni; x < xFim; x++)
                    {
                        int lo = 999, hi = 0;
                        for (int y = y0; y < y1; y++) { var c = bmp.GetPixel(x, y); int s = c.R + c.G + c.B; if (s < lo) lo = s; if (s > hi) hi = s; }
                        if (hi - lo < 150) continue;
                        if (grupos.Count > 0 && x - grupos[grupos.Count - 1][1] <= 3) grupos[grupos.Count - 1][1] = x;
                        else grupos.Add(new[] { x, x });
                    }
                    if (grupos.Count < 3) return new double[] { alt };
                    var cs = grupos.Skip(grupos.Count - 3).Select(gr => (gr[0] + gr[1]) / 2.0 + r.L).ToArray();
                    double p = (cs[2] - cs[0]) / 2.0;
                    // conferências: espaçamento igual, tamanho plausível e o fechar encostado na borda direita
                    if (Math.Abs((cs[1] - cs[0]) - (cs[2] - cs[1])) > 4 || p < 22 * e || p > 80 * e || Math.Abs(cs[2] + p / 2 - v.R) > 6)
                    {
                        Log("desenhos fora do padrão: " + string.Join(", ", cs.Select(x => x.ToString("0.#"))));
                        return new double[] { alt };
                    }
                    return new double[] { alt, Math.Round(p), cs.Average() };
                }
            }
            catch (Exception ex) { Log("medir barra: " + ex.Message); }
            return null;
        }

        static readonly System.Windows.Automation.Condition CondBotao = new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.Button);
        static readonly System.Windows.Automation.Condition CondFechar = new AndCondition(CondBotao, new OrCondition(
            new PropertyCondition(AutomationElement.NameProperty, "Fechar"),
            new PropertyCondition(AutomationElement.NameProperty, "Close"),
            new PropertyCondition(AutomationElement.AutomationIdProperty, "Close")));

        // botões desenhados pelo próprio app (Edge, Office, Electron): o UI Automation acha o "Fechar" e os vizinhos
        static Botao[] MedirUia(IntPtr h, Win32.RECT r)
        {
            try
            {
                var fechar = AutomationElement.FromHandle(h).FindFirst(TreeScope.Descendants, CondFechar);
                if (fechar == null || fechar.Current.IsOffscreen) return null;
                var fb = fechar.Current.BoundingRectangle;
                var pai = TreeWalker.ControlViewWalker.GetParent(fechar);
                var linha = pai.FindAll(TreeScope.Children, CondBotao).Cast<AutomationElement>()
                    .Select(e => e.Current.BoundingRectangle)
                    .Where(b => Math.Abs(b.Y - fb.Y) < 4 && Math.Abs(b.Height - fb.Height) < 4 && b.X < fb.X - 4)
                    .OrderBy(b => b.X).ToList();
                if (linha.Count < 2) return null;   // caixa de diálogo: só tem o fechar
                linha = linha.Skip(linha.Count - 2).ToList();
                return new[] { 0, 1 }.Select(i => new Botao { Tipo = i, DxDireita = r.R - linha[i].X, DyTopo = linha[i].Y - r.T, L = linha[i].Width, A = linha[i].Height }).ToArray();
            }
            catch { return null; }
        }

        // botões desenhados pelo Windows (Explorador de Arquivos e apps clássicos). Medido pixel a pixel contra o
        // vermelho do fechar: a largura informada inclui a borda invisível (8 px normal, 9 maximizada); os 3 botões
        // ocupam o resto, encostados na borda direita visível. Normal: 1 borda fina em cima. Maximizada: a faixa vem
        // deslocada pela borda invisível e o botão tem 2 bordas finas a menos de altura.
        static Botao[] MedirDwm(IntPtr h, Win32.RECT r)
        {
            var c = Win32.BotoesDwm(h);
            var v = Win32.Visivel(h);
            int borda = Math.Max(0, v.L - r.L), fino = Win32.GetSystemMetrics(6);
            bool max = Win32.IsZoomed(h);
            int ox = max ? borda : 0;
            double dir = Math.Min(r.L + ox + c.R, v.R);
            double l = Math.Round((c.R - c.L - borda) / 3.0);
            double esq = dir - 3 * l;
            double topo = max ? r.T + borda + c.T : r.T + c.T + fino;
            double baseY = max ? r.T + borda + c.B - 2 * fino : r.T + c.B;
            topo = Math.Max(topo, v.T); baseY = Math.Min(baseY, v.B);
            if (l < 20 || baseY - topo < 15) return null;
            return new[] { 0, 1 }.Select(i => new Botao { Tipo = i, DxDireita = r.R - (esq + i * l), DyTopo = topo - r.T, L = l, A = baseY - topo }).ToArray();
        }
    }
}
