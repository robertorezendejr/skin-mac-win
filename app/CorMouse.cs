// Mac Skin CorMouse: troca a cor de TODOS os cursores do mouse (seta, mãozinha, texto, ocupado, redimensionar...).
// A seta, o cursor de texto e a cruz são desenhados aqui; os outros vêm dos cursores do próprio Windows (C:\Windows\Cursors),
// sem o contorno preto e pintados na cor escolhida (as animações de "ocupado" também). Os arquivos vão para
// %APPDATA%\Mac Skin Dados\cursores\RRGGBB, o registro aponta para eles e o Windows recarrega os cursores.
// "Original" devolve os cursores que estavam antes da primeira troca.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace MacSkin
{
    static class CorMouse
    {
        const double L = 400, Raio = 22;
        static readonly FontFamily Fonte = new FontFamily("Inter, Segoe UI");
        static readonly string[,] Cores =
        {
            { "Preto", "#000000" }, { "Branco", "#FFFFFF" }, { "Vermelho", "#FF3B30" }, { "Laranja", "#FF9500" }, { "Amarelo", "#FFCC00" },
            { "Verde", "#34C759" }, { "Azul", "#007AFF" }, { "Roxo", "#AF52DE" }, { "Rosa", "#FF2D9B" }
        };
        // a seta em pixels de um quadro de 64, com a ponta em (0,0)
        static readonly Point[] Seta =
        {
            new Point(0, 0), new Point(21, 20.5), new Point(11.5, 20.5), new Point(16.5, 31), new Point(12, 32.5), new Point(7, 22.5), new Point(0, 29)
        };
        // cursores que vêm do Windows: nome no registro -> arquivo em C:\Windows\Cursors
        static readonly string[,] DoWindows =
        {
            { "Help", "aero_helpsel.cur" }, { "AppStarting", "aero_working.ani" }, { "Wait", "aero_busy.ani" }, { "NWPen", "aero_pen.cur" },
            { "SizeNS", "aero_ns.cur" }, { "SizeWE", "aero_ew.cur" }, { "SizeNWSE", "aero_nwse.cur" },
            { "SizeNESW", "aero_nesw.cur" }, { "SizeAll", "aero_move.cur" }, { "UpArrow", "aero_up.cur" }, { "Hand", "aero_link.cur" },
            { "Pin", "aero_pin.cur" }, { "Person", "aero_person.cur" }
        };
        static readonly string[] Todos =
        {
            "Arrow", "IBeam", "Crosshair", "Help", "AppStarting", "Wait", "NWPen", "No", "SizeNS", "SizeWE", "SizeNWSE", "SizeNESW", "SizeAll", "UpArrow", "Hand", "Pin", "Person"
        };
        const string ChaveCursores = @"Control Panel\Cursors";

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool SystemParametersInfo(uint acao, uint p, IntPtr pv, uint ini);

        static Window janela;
        static string Pasta { get { return Path.Combine(Substituicao.PastaDados, "cursores"); } }
        static string ArqOriginal { get { return Path.Combine(Substituicao.PastaDados, "cursor-original.txt"); } }
        static void Log(string m) { Comum.Log("dock.log", "cor do mouse: " + m); }

        // "#F0A", "F0A", "#FF00AA" ou "FF00AA" -> cor; null se não for hexadecimal válido
        public static Color? LerHex(string s)
        {
            s = (s ?? "").Trim().TrimStart('#');
            if (s.Length == 3) s = new string(new[] { s[0], s[0], s[1], s[1], s[2], s[2] });
            if (s.Length != 6 || !s.All(Uri.IsHexDigit)) return null;
            int v = Convert.ToInt32(s, 16);
            return Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
        }
        static string Hex(Color c) { return string.Format("#{0:X2}{1:X2}{2:X2}", c.R, c.G, c.B); }

        // a cor atual, se a seta for uma das nossas (cursores\RRGGBB\Arrow.cur)
        internal static Color? Atual()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(ChaveCursores))
                {
                    var v = k == null ? null : k.GetValue("Arrow", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
                    if (v == null || !v.StartsWith(Pasta, StringComparison.OrdinalIgnoreCase)) return null;
                    return LerHex(Path.GetFileName(Path.GetDirectoryName(v)));
                }
            }
            catch { return null; }
        }

        public static void Aplicar(Color c)
        {
            try
            {
                string pastaCor = Path.Combine(Pasta, Hex(c).Substring(1));
                Directory.CreateDirectory(pastaCor);
                var arqs = new Dictionary<string, string>();
                Action<string, string, byte[]> gravar = (nome, ext, bytes) =>
                {
                    if (bytes == null) return;
                    string a = Path.Combine(pastaCor, nome + ext);
                    File.WriteAllBytes(a, bytes); arqs[nome] = a;
                };
                gravar("Arrow", ".cur", Desenhar(c, FormaSeta, new Point(1, 1)));
                gravar("IBeam", ".cur", Desenhar(c, FormaTexto, new Point(32, 32)));
                gravar("Crosshair", ".cur", Desenhar(c, FormaCruz, new Point(32, 32)));
                gravar("No", ".cur", Desenhar(c, FormaProibido, new Point(18, 18)));
                string win = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Cursors");
                for (int i = 0; i < DoWindows.GetLength(0); i++)
                {
                    string origem = Path.Combine(win, DoWindows[i, 1]);
                    if (!File.Exists(origem)) continue;
                    try { gravar(DoWindows[i, 0], Path.GetExtension(origem), Recolorir(File.ReadAllBytes(origem), c)); }
                    catch (Exception e) { Log(DoWindows[i, 1] + ": " + e.Message); }
                }
                using (var k = Registry.CurrentUser.CreateSubKey(ChaveCursores))
                {
                    // guarda os cursores de antes, que ainda não sejam nossos (a versão antiga só guardava a seta, numa linha sem "=")
                    var antes = new Dictionary<string, string>();
                    if (File.Exists(ArqOriginal))
                    {
                        var linhas = File.ReadAllLines(ArqOriginal);
                        if (linhas.Length == 1 && !linhas[0].Contains("=")) antes["Arrow"] = linhas[0];
                        else foreach (var l in linhas) { int i = l.IndexOf('='); if (i > 0) antes[l.Substring(0, i)] = l.Substring(i + 1); }
                    }
                    foreach (var n in Todos)
                    {
                        var v = k.GetValue(n, "", RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? "";
                        if (!antes.ContainsKey(n) && !v.StartsWith(Pasta, StringComparison.OrdinalIgnoreCase)) antes[n] = v;
                    }
                    File.WriteAllLines(ArqOriginal, Todos.Where(antes.ContainsKey).Select(n => n + "=" + antes[n]));
                    foreach (var a in arqs) k.SetValue(a.Key, a.Value, RegistryValueKind.ExpandString);
                }
                Recarregar();
                // as cores anteriores já não são usadas (o Windows carregou as novas na memória)
                foreach (var d in Directory.GetDirectories(Pasta))
                    if (!string.Equals(d, pastaCor, StringComparison.OrdinalIgnoreCase)) try { Directory.Delete(d, true); } catch { }
                foreach (var f in Directory.GetFiles(Pasta, "seta-*.cur")) try { File.Delete(f); } catch { }
                CursorPintado.MudarCor(c);
                Log(Hex(c) + " (" + arqs.Count + " cursores)");
            }
            catch (Exception e) { Log("erro: " + e.Message); }
        }

        public static void Restaurar()
        {
            try
            {
                if (!File.Exists(ArqOriginal)) return;
                var linhas = File.ReadAllLines(ArqOriginal);
                using (var k = Registry.CurrentUser.CreateSubKey(ChaveCursores))
                {
                    if (linhas.Length == 1 && !linhas[0].Contains("=")) k.SetValue("Arrow", linhas[0], RegistryValueKind.ExpandString);   // formato antigo: só a seta
                    else foreach (var l in linhas)
                    {
                        int i = l.IndexOf('='); if (i <= 0) continue;
                        k.SetValue(l.Substring(0, i), l.Substring(i + 1), RegistryValueKind.ExpandString);
                    }
                }
                Recarregar();
                File.Delete(ArqOriginal);
                CursorPintado.MudarCor(null);
                Log("original restaurado");
            }
            catch (Exception e) { Log("erro ao restaurar: " + e.Message); }
        }

        static void Recarregar() { SystemParametersInfo(0x0057, 0, IntPtr.Zero, 0x01 | 0x02); }   // SPI_SETCURSORS, grava e avisa

        // ---- desenhados aqui (medidas num quadro de 64) ----
        static Geometry FormaSeta(double s)
        {
            var geo = new StreamGeometry();
            using (var g = geo.Open())
            {
                Func<Point, Point> p = x => new Point(s + x.X * s, s + x.Y * s);
                g.BeginFigure(p(Seta[0]), true, true);
                g.PolyLineTo(Seta.Skip(1).Select(p).ToList(), true, true);
            }
            return geo;
        }
        static Geometry Retangulos(double s, params double[] r)
        {
            var gg = new GeometryGroup { FillRule = FillRule.Nonzero };
            for (int i = 0; i < r.Length; i += 4) gg.Children.Add(new RectangleGeometry(new Rect(r[i] * s, r[i + 1] * s, r[i + 2] * s, r[i + 3] * s), 0.6 * s, 0.6 * s));
            return gg;
        }
        // cursor de texto: haste com serifas em cima e embaixo
        static Geometry FormaTexto(double s) { return Retangulos(s, 30.5, 15, 3, 34, 25, 13, 14, 3, 25, 48, 14, 3); }
        static Geometry FormaCruz(double s) { return Retangulos(s, 30.5, 15, 3, 34, 15, 30.5, 34, 3); }
        // proibido: anel com a barra diagonal, vazado por dentro
        static Geometry FormaProibido(double s)
        {
            var centro = new Point(18 * s, 18 * s);
            var fora = new EllipseGeometry(centro, 15.5 * s, 15.5 * s);
            var anel = new CombinedGeometry(GeometryCombineMode.Exclude, fora, new EllipseGeometry(centro, 11.5 * s, 11.5 * s));
            var barra = new RectangleGeometry(new Rect(centro.X - 16 * s, centro.Y - 2 * s, 32 * s, 4 * s)) { Transform = new RotateTransform(45, centro.X, centro.Y) };
            return new CombinedGeometry(GeometryCombineMode.Union, anel, new CombinedGeometry(GeometryCombineMode.Intersect, barra, fora));
        }

        // .cur com quadros de 32 a 128 px (o Windows escolhe pelo tamanho do ponteiro e pela escala da tela)
        static byte[] Desenhar(Color c, Func<double, Geometry> forma, Point quente64)
        {
            var tamanhos = new[] { 32, 48, 64, 96, 128 };
            var quadros = tamanhos.Select(t => QuadroBmp(c, t, forma(t / 64.0))).ToList();
            var quentes = tamanhos.Select(t => new Point(Math.Round(quente64.X * t / 64), Math.Round(quente64.Y * t / 64))).ToList();
            return MontarCur(tamanhos, quentes, quadros);
        }

        static byte[] MontarCur(IList<int> tamanhos, IList<Point> quentes, IList<byte[]> quadros)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write((ushort)0); w.Write((ushort)2); w.Write((ushort)quadros.Count);
                int pos = 6 + 16 * quadros.Count;
                for (int i = 0; i < quadros.Count; i++)
                {
                    int t = tamanhos[i];
                    w.Write((byte)(t >= 256 ? 0 : t)); w.Write((byte)(t >= 256 ? 0 : t)); w.Write((byte)0); w.Write((byte)0);
                    w.Write((ushort)quentes[i].X); w.Write((ushort)quentes[i].Y);
                    w.Write(quadros[i].Length); w.Write(pos);
                    pos += quadros[i].Length;
                }
                foreach (var q in quadros) w.Write(q);
                return ms.ToArray();
            }
        }

        // tudo na cor escolhida, sem contorno
        static byte[] QuadroBmp(Color c, int t, Geometry geo)
        {
            var dv = new DrawingVisual();
            using (var dc = dv.RenderOpen()) dc.DrawGeometry(new SolidColorBrush(c), null, geo);
            var rtb = new RenderTargetBitmap(t, t, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            var bgra = new FormatConvertedBitmap(rtb, PixelFormats.Bgra32, null, 0);   // o .cur usa alfa direto, não pré-multiplicado
            var px = new byte[t * t * 4];
            bgra.CopyPixels(px, t * 4, 0);

            int linhaMascara = (t + 31) / 32 * 4;
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(40); w.Write(t); w.Write(t * 2); w.Write((ushort)1); w.Write((ushort)32);
                w.Write(0); w.Write(t * t * 4 + linhaMascara * t); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
                for (int y = t - 1; y >= 0; y--) w.Write(px, y * t * 4, t * 4);   // BMP vai de baixo para cima
                w.Write(new byte[linhaMascara * t]);   // máscara AND zerada: vale o alfa
                return ms.ToArray();
            }
        }

        // ---- cursores do Windows repintados ----
        // o contorno preto some (o alfa cai com o escuro) e o resto fica na cor escolhida
        // nas animações de "ocupado", a faixa que gira é de um tom diferente do anel: ela vira um tom mais claro da cor
        // (ou mais escuro, se a cor já for clara), senão a rodinha pareceria parada
        static void Pintar(byte[] b, int ini, int n, Color c, bool animado = false)
        {
            double corte = double.MaxValue;
            if (animado)
            {
                double lmin = 255, lmax = 0;
                for (int i = ini; i < ini + n * 4; i += 4)
                {
                    if (b[i + 3] < 200 || Satur(b, i) < 80) continue;
                    double l = Luz(b, i); lmin = Math.Min(lmin, l); lmax = Math.Max(lmax, l);
                }
                if (lmax - lmin > 15) corte = (lmin + lmax) / 2;
            }
            bool clara = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) > 170;
            Color faixa = clara ? Color.FromRgb((byte)(c.R * 0.55), (byte)(c.G * 0.55), (byte)(c.B * 0.55))
                                : Color.FromRgb((byte)(c.R + (255 - c.R) * 0.5), (byte)(c.G + (255 - c.G) * 0.5), (byte)(c.B + (255 - c.B) * 0.5));
            for (int i = ini; i < ini + n * 4; i += 4)
            {
                int max = Math.Max(b[i], Math.Max(b[i + 1], b[i + 2]));
                double k = Math.Min(1, Math.Max(0, (max - 60) / 150.0));
                Color d = Satur(b, i) >= 80 && Luz(b, i) > corte ? faixa : c;
                b[i] = d.B; b[i + 1] = d.G; b[i + 2] = d.R; b[i + 3] = (byte)Math.Round(b[i + 3] * k);
            }
        }
        static double Luz(byte[] b, int i) { return 0.299 * b[i + 2] + 0.587 * b[i + 1] + 0.114 * b[i]; }
        static int Satur(byte[] b, int i) { return Math.Max(b[i], Math.Max(b[i + 1], b[i + 2])) - Math.Min(b[i], Math.Min(b[i + 1], b[i + 2])); }

        // .cur/.ico (ou um .ani, quadro a quadro)
        static byte[] Recolorir(byte[] b, Color c, bool animado = false)
        {
            if (b.Length > 12 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F') return RecolorirAni(b, c);
            int n = BitConverter.ToUInt16(b, 4);
            var tamanhos = new List<int>(); var quentes = new List<Point>(); var quadros = new List<byte[]>();
            for (int i = 0; i < n; i++)
            {
                int o = 6 + 16 * i, tam = BitConverter.ToInt32(b, o + 8), off = BitConverter.ToInt32(b, o + 12);
                var img = new byte[tam]; Array.Copy(b, off, img, 0, tam);
                int t = b[o] == 0 ? 256 : b[o];
                if (img[1] == 'P' && img[2] == 'N' && img[3] == 'G')
                {
                    var dec = BitmapDecoder.Create(new MemoryStream(img), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    var f = new FormatConvertedBitmap(dec.Frames[0], PixelFormats.Bgra32, null, 0);
                    int pw = f.PixelWidth, ph = f.PixelHeight; var px = new byte[pw * ph * 4];
                    f.CopyPixels(px, pw * 4, 0);
                    Pintar(px, 0, pw * ph, c, animado);
                    var enc = new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(BitmapSource.Create(pw, ph, 96, 96, PixelFormats.Bgra32, null, px, pw * 4)));
                    using (var ms = new MemoryStream()) { enc.Save(ms); img = ms.ToArray(); }
                }
                else if (BitConverter.ToUInt16(img, 14) == 32)
                {
                    int cab = BitConverter.ToInt32(img, 0), w = BitConverter.ToInt32(img, 4), h = Math.Abs(BitConverter.ToInt32(img, 8)) / 2;
                    Pintar(img, cab, w * h, c, animado);
                }
                else continue;   // quadros de 1 bit (antigos) ficam de fora: o Windows usa os de 32 bits
                tamanhos.Add(t); quentes.Add(new Point(BitConverter.ToUInt16(b, o + 4), BitConverter.ToUInt16(b, o + 6))); quadros.Add(img);
            }
            return quadros.Count == 0 ? null : MontarCur(tamanhos, quentes, quadros);
        }

        // RIFF ACON: repinta cada quadro "icon" da lista "fram" e refaz os tamanhos
        static byte[] RecolorirAni(byte[] b, Color c)
        {
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(b, 0, 12);   // RIFF, tamanho (acertado no fim), ACON
                int p = 12;
                while (p + 8 <= b.Length)
                {
                    string id = System.Text.Encoding.ASCII.GetString(b, p, 4); int tam = BitConverter.ToInt32(b, p + 4);
                    if (id == "LIST" && System.Text.Encoding.ASCII.GetString(b, p + 8, 4) == "fram")
                    {
                        var lista = new MemoryStream(); var lw = new BinaryWriter(lista);
                        lw.Write(b, p + 8, 4);
                        int q = p + 12, fim = p + 8 + tam;
                        while (q + 8 <= fim)
                        {
                            string sid = System.Text.Encoding.ASCII.GetString(b, q, 4); int st = BitConverter.ToInt32(b, q + 4);
                            var dados = new byte[st]; Array.Copy(b, q + 8, dados, 0, st);
                            if (sid == "icon") dados = Recolorir(dados, c, true) ?? dados;
                            lw.Write(b, q, 4); lw.Write(dados.Length); lw.Write(dados); if (dados.Length % 2 == 1) lw.Write((byte)0);
                            q += 8 + st + (st % 2);
                        }
                        lw.Flush();
                        w.Write(b, p, 4); w.Write((int)lista.Length); w.Write(lista.ToArray());
                    }
                    else { w.Write(b, p, 8 + tam); if (tam % 2 == 1 && p + 8 + tam < b.Length) w.Write(b[p + 8 + tam]); }
                    p += 8 + tam + (tam % 2);
                }
                w.Flush();
                var r = ms.ToArray();
                BitConverter.GetBytes(r.Length - 8).CopyTo(r, 4);
                return r;
            }
        }


        static Geometry SetaPrevia(double tam)
        {
            double s = tam / 33;
            var geo = new StreamGeometry();
            using (var g = geo.Open())
            {
                g.BeginFigure(new Point(Seta[0].X * s, Seta[0].Y * s), true, true);
                g.PolyLineTo(Seta.Skip(1).Select(x => new Point(x.X * s, x.Y * s)).ToList(), true, true);
            }
            return geo;
        }

        // cartão de vidro: bolinhas de cores, campo hexadecimal, "Original" e "Pronto"
        public static void AbrirEditor()
        {
            if (janela != null) { janela.Activate(); return; }
            bool claro = Comum.TemaClaro();
            Brush texto = Comum.Cor(claro ? "#E6000000" : "#FFFFFFFF"), suave = Comum.Cor(claro ? "#99000000" : "#B3FFFFFF");
            Brush campoFundo = Comum.Cor(claro ? "#1A000000" : "#26FFFFFF");
            var w = new Window
            {
                Title = "Mac Skin Cor do mouse", WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
                Topmost = true, Background = Brushes.Transparent, Width = L, SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.Manual, Left = -10000, Top = -10000
            };
            janela = w;
            // seta que não é nossa (a do Windows ou outra): nada marcado e campo vazio
            Color? atual = Atual();
            Color cor = atual ?? Color.FromArgb(0, 0, 0, 0);

            var previa = new System.Windows.Shapes.Path { Data = SetaPrevia(30), Fill = new SolidColorBrush(cor), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 4, 0, 0) };
            var iconeVidro = new Border { Width = 48, Height = 48, CornerRadius = new CornerRadius(24), Background = campoFundo, VerticalAlignment = VerticalAlignment.Top, Child = previa };
            var cabeca = new StackPanel { Margin = new Thickness(14, 2, 0, 0) };
            cabeca.Children.Add(new TextBlock { Text = "Cor do mouse", FontFamily = Fonte, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = texto });
            cabeca.Children.Add(new TextBlock { Text = "Escolha uma cor ou digite o código hexadecimal.", FontFamily = Fonte, FontSize = 13, Foreground = suave, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) });
            var topo = new DockPanel();
            DockPanel.SetDock(iconeVidro, System.Windows.Controls.Dock.Left);
            topo.Children.Add(iconeVidro); topo.Children.Add(cabeca);

            var campo = new TextBox
            {
                Text = atual == null ? "#" : Hex(cor), FontFamily = Fonte, FontSize = 13, Foreground = texto, CaretBrush = texto, Background = Brushes.Transparent,
                BorderThickness = new Thickness(0), VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 7, Padding = new Thickness(4, 0, 4, 0)
            };
            var campoBorda = new Border { Height = 32, CornerRadius = new CornerRadius(10), Background = campoFundo, BorderThickness = new Thickness(1), BorderBrush = Brushes.Transparent, Padding = new Thickness(8, 0, 8, 0), Child = campo };

            var bolinhas = new List<Border>();
            Action<Color> mostrar = c =>
            {
                cor = c;
                previa.Fill = new SolidColorBrush(c);
                foreach (var b in bolinhas) b.BorderBrush = ((Color)b.Tag) == c ? Comum.Cor("#FF007AFF") : Brushes.Transparent;
            };
            Action<Color> escolher = c => { mostrar(c); campo.Text = Hex(c); campoBorda.BorderBrush = Brushes.Transparent; Aplicar(c); };

            var paleta = new WrapPanel { Margin = new Thickness(0, 20, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
            for (int i = 0; i < Cores.GetLength(0); i++)
            {
                var c = LerHex(Cores[i, 1]).Value;
                var miolo = new Border
                {
                    Width = 26, Height = 26, CornerRadius = new CornerRadius(13), Background = new SolidColorBrush(c),
                    BorderThickness = new Thickness(1), BorderBrush = Comum.Cor(claro ? "#33000000" : "#40FFFFFF")
                };
                var anel = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), BorderThickness = new Thickness(2), Margin = new Thickness(2), Cursor = Cursors.Hand, Background = Brushes.Transparent, Child = miolo, Tag = c, ToolTip = Cores[i, 0] };
                anel.MouseLeftButtonUp += delegate { escolher(c); };
                bolinhas.Add(anel); paleta.Children.Add(anel);
            }

            Func<string, bool, Border> botao = (rotulo, destaque) =>
            {
                var fundo = Comum.Cor(destaque ? "#FF007AFF" : (claro ? "#1A000000" : "#26FFFFFF")); var realce = Comum.Cor(destaque ? "#FF2E91FF" : (claro ? "#2E000000" : "#40FFFFFF"));
                var bt = new Border
                {
                    MinWidth = 84, Height = 32, CornerRadius = new CornerRadius(16), Background = fundo, Cursor = Cursors.Hand, Padding = new Thickness(14, 0, 14, 0),
                    Child = new TextBlock { Text = rotulo, FontFamily = Fonte, FontSize = 13, FontWeight = destaque ? FontWeights.SemiBold : FontWeights.Normal, Foreground = destaque ? Brushes.White : texto, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
                };
                bt.MouseEnter += delegate { bt.Background = realce; }; bt.MouseLeave += delegate { bt.Background = fundo; };
                return bt;
            };

            Action aplicarCampo = () =>
            {
                var c = LerHex(campo.Text);
                if (c == null) { campoBorda.BorderBrush = Comum.Cor("#FFFF3B30"); return; }
                escolher(c.Value);
            };
            var aplicar = botao("Aplicar", false);
            aplicar.Margin = new Thickness(10, 0, 0, 0);
            aplicar.MouseLeftButtonUp += delegate { aplicarCampo(); };
            campo.TextChanged += delegate
            {
                var c = LerHex(campo.Text);
                campoBorda.BorderBrush = Brushes.Transparent;
                if (c != null) previa.Fill = new SolidColorBrush(c.Value);   // prévia enquanto digita; aplica no Enter ou em "Aplicar"
            };
            campo.KeyDown += (s, e) => { if (e.Key == Key.Enter) { aplicarCampo(); e.Handled = true; } };
            var linhaHex = new DockPanel { Margin = new Thickness(0, 18, 0, 0) };
            var rotuloHex = new TextBlock { Text = "Hexadecimal", FontFamily = Fonte, FontSize = 13, Foreground = suave, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
            DockPanel.SetDock(rotuloHex, System.Windows.Controls.Dock.Left); DockPanel.SetDock(aplicar, System.Windows.Controls.Dock.Right);
            linhaHex.Children.Add(rotuloHex); linhaHex.Children.Add(aplicar); linhaHex.Children.Add(campoBorda);

            var original = botao("Original", false);
            original.ToolTip = "Volta ao mouse de antes da primeira troca";
            original.MouseLeftButtonUp += delegate { Restaurar(); mostrar(Color.FromArgb(0, 0, 0, 0)); campo.Text = "#"; previa.Fill = texto; };
            var pronto = botao("Pronto", true);
            pronto.HorizontalAlignment = HorizontalAlignment.Right;
            pronto.MouseLeftButtonUp += delegate { w.Close(); };
            var rodape = new DockPanel { Margin = new Thickness(0, 22, 0, 0), LastChildFill = false };
            DockPanel.SetDock(original, System.Windows.Controls.Dock.Left); DockPanel.SetDock(pronto, System.Windows.Controls.Dock.Right);
            rodape.Children.Add(original); rodape.Children.Add(pronto);

            var pilha = new StackPanel { Margin = new Thickness(24, 22, 24, 20) };
            pilha.Children.Add(topo); pilha.Children.Add(paleta); pilha.Children.Add(linhaHex); pilha.Children.Add(rodape);
            var aro = new Border { CornerRadius = new CornerRadius(Raio), BorderThickness = new Thickness(4), BorderBrush = Comum.Cor(claro ? "#8CEDEDEF" : "#8C3A3A3E"), IsHitTestVisible = false };
            var cartao = new Border
            {
                CornerRadius = new CornerRadius(Raio), BorderThickness = new Thickness(1),
                BorderBrush = claro ? Comum.Degrade("#F2FFFFFF", "#66FFFFFF") : Comum.Degrade("#B3FFFFFF", "#33FFFFFF"),
                Background = claro ? Comum.Degrade("#55FFFFFF", "#14FFFFFF") : Comum.Degrade("#40FFFFFF", "#0EFFFFFF"), Child = pilha
            };
            var raiz = new Grid(); raiz.Children.Add(aro); raiz.Children.Add(cartao);
            w.Content = raiz;
            mostrar(cor);
            if (atual == null) previa.Fill = texto;

            // arrastar pelo cabeçalho (nos botões, o DragMove engoliria o clique)
            topo.Background = Brushes.Transparent;
            topo.MouseLeftButtonDown += delegate { try { w.DragMove(); } catch { } };
            w.SourceInitialized += delegate
            {
                var hw = new WindowInteropHelper(w).Handle;
                HwndSource.FromHwnd(hw).CompositionTarget.BackgroundColor = Colors.Transparent;
                Win32.Vidro(hw, claro ? 0x1EF8F6F6 : 0x24383030, true);
            };
            w.KeyDown += (s, e) => { if (e.Key == Key.Escape) w.Close(); };
            w.Closed += delegate { if (janela == w) janela = null; };
            w.Show();
            w.UpdateLayout();
            w.Left = (SystemParameters.PrimaryScreenWidth - w.ActualWidth) / 2; w.Top = (SystemParameters.PrimaryScreenHeight - w.ActualHeight) / 2 - 40;
            w.Activate();
            campo.Focus(); campo.SelectAll();
        }
    }
}
