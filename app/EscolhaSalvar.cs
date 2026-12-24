// Mac Skin Escolha, painel de salvar: a caixa "Salvar como" com o desenho do macOS. De cima para baixo: "Salvar Como", a barra
// com voltar/avançar, exibição, ordem, a pasta de destino e a busca; os arquivos (apagados, só as pastas são destino);
// "Formato de Arquivo" e "Opções…"; e "Nova Pasta" à esquerda de Cancelar e Salvar. O ⌃ recolhe tudo, como no Mac.
// Os formatos são os da própria caixa do programa: escolher um aqui escolhe lá.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace MacSkin
{
    static partial class Escolha
    {
        static readonly string PrefsSalvar = Path.Combine(Comum.Dir, "escolha-salvar.txt");   // exibição|recolhido

        partial class Seletor
        {
            const double AltNome = 58, AltBarra = 46, AltRodape = 54;
            double altFormato;
            string pastaInicial;
            Border novaPasta, popPasta, popFormato, bExibir;
            TextBlock textoPasta, textoFormato, rotuloOnde, setaRecolher;
            Image iconePasta;
            FrameworkElement grupoEsq, grupoBusca, painelLateral;
            Grid gradeSalvar;
            bool recolhido;
            double larguraCheia, alturaCheia, larguraLateral;
            IntPtr comboTipos; readonly List<string> formatos = new List<string>(); int formato = -1;

            Brush Rec(string n) { return (Brush)w.Resources[n]; }

            void MontarSalvar()
            {
                Brush texto = Rec("Texto"), borda = Rec("Borda");
                Brush destaque = CorDoPrograma();
                pastaInicial = f.Atual;
                f.Acento(destaque);
                w.Resources["OpArquivo"] = 0.42;
                w.Resources["AltCelula"] = 26.0; w.Resources["FonteCelula"] = 13.0; w.Resources["IcoCelula"] = 18.0;   // linhas baixas, como no painel do Mac
                w.Width = 1000; w.Height = 680; w.MinWidth = 720; w.MinHeight = 460;

                // some o que o painel do Mac não tem: botões da janela, título, contagem e o caminho embaixo
                var raiz = (Grid)w.FindName("raiz");
                painelLateral = raiz.Children.OfType<Border>().First();
                foreach (var t in raiz.Children.OfType<TextBlock>()) t.Visibility = Visibility.Collapsed;
                var gl = (Grid)((Border)painelLateral).Child;
                gl.RowDefinitions[1].Height = new GridLength(0);
                gl.Children.OfType<ScrollViewer>().First().Margin = new Thickness(0, 6, 0, 8);
                var caminho = (Border)w.FindName("caminhoFundo");
                var grade = gradeSalvar = (Grid)caminho.Parent;
                grade.Children.OfType<DockPanel>().First().Visibility = Visibility.Collapsed;
                // Ctrl+L continua valendo: a linha do caminho só aparece enquanto se digita nela
                grade.RowDefinitions[3].Height = GridLength.Auto;
                caminho.Height = 30;
                caminho.SetBinding(UIElement.VisibilityProperty, new Binding("Visibility") { Source = w.FindName("endereco") });

                foreach (UIElement c in grade.Children) Grid.SetRow(c, Grid.GetRow(c) + 1);
                grade.RowDefinitions.Insert(0, new RowDefinition { Height = new GridLength(AltNome) });
                grade.RowDefinitions[1].Height = new GridLength(AltBarra);

                // ---- Salvar Como
                nome = new TextBox
                {
                    Text = Texto(Filho(caixa, "Edit", 1001)), Padding = new Thickness(6, 4, 6, 4), BorderThickness = new Thickness(0),
                    Background = Brushes.Transparent, Foreground = texto, CaretBrush = texto, SelectionBrush = destaque, VerticalContentAlignment = VerticalAlignment.Center
                };
                System.Windows.Automation.AutomationProperties.SetName(nome, "Salvar Como");
                nome.TextChanged += delegate { Atualizar(); };
                nome.KeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; if (ok.IsEnabled) Confirmar(); } };
                var campo = new Border { Width = 300, Height = 28, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), BorderBrush = borda, Background = Rec("Campo"), Child = nome };
                nome.GotKeyboardFocus += delegate { campo.BorderBrush = destaque; };
                nome.LostKeyboardFocus += delegate { campo.BorderBrush = borda; };
                var linhaNome = Linha(Rotulo("Salvar Como:"), campo);
                linhaNome.Margin = new Thickness(0, 10, 0, 0);
                WindowChrome.SetIsHitTestVisibleInChrome(campo, true);
                Por(grade, linhaNome, 0);
                extensoes = ExtensoesDaCaixa(nome.Text);

                // ---- barra: voltar/avançar, exibição, ordem | pasta de destino e ⌃ | busca
                var barra = new Grid { Margin = new Thickness(14, 0, 14, 0) };
                barra.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                barra.ColumnDefinitions.Add(new ColumnDefinition());
                barra.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var nav = (Border)((StackPanel)((Button)w.FindName("voltar")).Parent).Parent;
                Soltar(nav); nav.CornerRadius = new CornerRadius(7); nav.Padding = new Thickness(0);
                bExibir = Pilula(Glifo("\uF0E2", 13)); bExibir.ToolTip = "Exibição"; MostrarExibicao();
                bExibir.MouseLeftButtonUp += delegate { MenuExibir(); };
                var bOrdem = Pilula(Glifo("\uE8CB", 13)); bOrdem.ToolTip = "Ordenar por";
                bOrdem.MouseLeftButtonUp += delegate
                {
                    var m = Menu(bOrdem);
                    foreach (var o in new[] { "Nome", "Tipo", "Data", "Tamanho" }) { string campoOrdem = o; Opcao(m, o == "Data" ? "Data de Modificação" : o, f.OrdemAtual == o, () => f.OrdenarPor(campoOrdem)); }
                    m.IsOpen = true;
                };
                var esq = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                esq.Children.Add(nav); esq.Children.Add(bExibir); esq.Children.Add(bOrdem);
                grupoEsq = esq; barra.Children.Add(esq);

                iconePasta = new Image { Width = 16, Height = 16, Margin = new Thickness(0, 0, 6, 0) };
                popPasta = Popup(iconePasta, 220, out textoPasta);
                popPasta.MouseLeftButtonUp += delegate { MenuPasta(); };
                setaRecolher = Glifo("\uE70E", 10);
                var bRecolher = Pilula(setaRecolher, false); bRecolher.ToolTip = "Mostrar ou ocultar os arquivos"; bRecolher.Width = 28; bRecolher.Padding = new Thickness(0);
                bRecolher.MouseLeftButtonUp += delegate { Recolher(!recolhido); GravarPrefs(); };
                rotuloOnde = Rotulo("Onde:"); rotuloOnde.Visibility = Visibility.Collapsed;
                var meio = Linha(rotuloOnde, popPasta, bRecolher);
                Grid.SetColumn(meio, 1); barra.Children.Add(meio);

                var busca = (Border)((Grid)((TextBox)w.FindName("busca")).Parent).Parent;
                Soltar(busca); busca.Width = 180; busca.Height = 28; busca.CornerRadius = new CornerRadius(7); busca.Margin = new Thickness(0);
                Grid.SetColumn(busca, 2); barra.Children.Add(busca); grupoBusca = busca;
                Por(grade, new Border { BorderBrush = borda, BorderThickness = new Thickness(0, 0, 0, 1), Child = barra }, 1);

                // ---- Formato de Arquivo e Opções…
                LerFormatos();
                var pilha = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                if (formatos.Count > 0)
                {
                    popFormato = Popup(null, 380, out textoFormato);
                    textoFormato.Text = Bonito(formato >= 0 ? formatos[formato] : Texto(comboTipos));
                    popFormato.MouseLeftButtonUp += delegate { MenuFormato(); };
                    pilha.Children.Add(Linha(Rotulo("Formato de Arquivo:"), popFormato));
                }
                var opcoes = Botao("Opções…", false, texto); Mac(opcoes); opcoes.HorizontalAlignment = HorizontalAlignment.Center; opcoes.Margin = new Thickness(0, formatos.Count > 0 ? 10 : 0, 0, 0);
                opcoes.ToolTip = "Abre a caixa do Windows, com as opções próprias do programa (ferramentas, autores, miniatura…)";
                opcoes.MouseLeftButtonUp += delegate { AbrirOpcoes(); };
                pilha.Children.Add(opcoes);
                altFormato = formatos.Count > 0 ? 96 : 52;
                grade.RowDefinitions.Add(new RowDefinition { Height = new GridLength(altFormato) });
                Por(grade, new Border { BorderBrush = borda, BorderThickness = new Thickness(0, 1, 0, 0), Child = pilha }, grade.RowDefinitions.Count - 1);

                // ---- Nova Pasta | Cancelar, Salvar
                var rodape = new DockPanel { Margin = new Thickness(16, 0, 16, 0), LastChildFill = false };
                novaPasta = Botao("Nova Pasta", false, texto); Mac(novaPasta); novaPasta.Margin = new Thickness(0);
                novaPasta.ToolTip = "Nova Pasta (Ctrl+Shift+N)";
                novaPasta.MouseLeftButtonUp += delegate { CriarPasta(); };
                rodape.Children.Add(novaPasta);
                string rotulo = Texto(Filho(caixa, "Button", 1)).Replace("&", "");
                ok = Botao(rotulo.Length > 0 ? rotulo : "Salvar", true, texto, destaque); Mac(ok); okTexto = (TextBlock)ok.Child;
                ok.MouseLeftButtonUp += delegate { if (ok.IsEnabled) Confirmar(); };
                var cancelar = Botao("Cancelar", false, texto); Mac(cancelar);
                cancelar.MouseLeftButtonUp += delegate { Cancelar(); };
                DockPanel.SetDock(ok, System.Windows.Controls.Dock.Right); DockPanel.SetDock(cancelar, System.Windows.Controls.Dock.Right);
                rodape.Children.Add(ok); rodape.Children.Add(cancelar);
                grade.RowDefinitions.Add(new RowDefinition { Height = new GridLength(AltRodape) });
                Por(grade, new Border { BorderBrush = borda, BorderThickness = new Thickness(0, 1, 0, 0), Child = rodape }, grade.RowDefinitions.Count - 1);

                w.PreviewKeyDown += (s, e) =>
                {
                    if (e.Key != Key.N || Keyboard.Modifiers != (ModifierKeys.Control | ModifierKeys.Shift)) return;
                    e.Handled = true; CriarPasta();
                };
                ((GridView)((ListView)w.FindName("lista")).View).Columns[0].Width = 300;   // a janela é mais estreita que a do Finder
                LerPrefs();
            }

            // ---------- peças ----------
            static void Por(Grid g, UIElement e, int linha) { Grid.SetRow(e, linha); g.Children.Add(e); }
            static void Soltar(FrameworkElement e) { ((Panel)e.Parent).Children.Remove(e); }

            static StackPanel Linha(params UIElement[] itens)
            {
                var s = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                foreach (var i in itens) s.Children.Add(i);
                return s;
            }

            TextBlock Rotulo(string t) { return new TextBlock { Text = t, Foreground = Rec("Texto"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) }; }

            TextBlock Glifo(string g, double tam)
            {
                return new TextBlock { Text = g, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = tam, Foreground = Rec("Texto"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            }

            // botões do Mac: retângulo baixo de cantos pouco arredondados, no lugar da pílula do Finder
            static void Mac(Border b) { b.CornerRadius = new CornerRadius(7); b.Height = 28; b.Cursor = Cursors.Arrow; b.VerticalAlignment = VerticalAlignment.Center; ((TextBlock)b.Child).FontWeight = FontWeights.Normal; }

            void Realce(Border b)
            {
                b.MouseEnter += delegate { b.Background = Rec("Hover"); };
                b.MouseLeave += delegate { b.Background = Rec("Pilula"); };
            }

            Border Pilula(UIElement icone, bool seta = true)
            {
                UIElement dentro = icone;
                if (seta) { var g = Glifo("\uE70D", 8); g.Margin = new Thickness(8, 0, 0, 0); dentro = Linha(icone, g); }
                var b = new Border { Height = 28, CornerRadius = new CornerRadius(7), Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(8, 0, 0, 0), Background = Rec("Pilula"), Child = dentro };
                Realce(b); return b;
            }

            // botão de menu do Mac: texto à esquerda e as duas setinhas ⌃⌄ à direita
            Border Popup(Image icone, double largura, out TextBlock t)
            {
                var d = new DockPanel();
                var setas = new System.Windows.Shapes.Path { Data = Geometry.Parse("M1,4 L4,1 L7,4 M1,8 L4,11 L7,8"), Stroke = Rec("Texto"), StrokeThickness = 1.4, Width = 8, Height = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
                DockPanel.SetDock(setas, System.Windows.Controls.Dock.Right); d.Children.Add(setas);
                if (icone != null) d.Children.Add(icone);
                t = new TextBlock { Foreground = Rec("Texto"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
                d.Children.Add(t);
                var b = new Border { Width = largura, Height = 28, CornerRadius = new CornerRadius(7), Padding = new Thickness(10, 0, 9, 0), Background = Rec("Pilula"), Child = d };
                Realce(b); return b;
            }

            static ContextMenu Menu(UIElement alvo)
            {
                var m = new ContextMenu { PlacementTarget = alvo };
                MenuVidro.Aplicar(m, false, true);
                return m;
            }

            static void Opcao(ContextMenu m, object rotulo, bool marcada, Action acao)
            {
                var i = new MenuItem { Header = rotulo, IsChecked = marcada };
                i.Click += delegate { acao(); };
                m.Items.Add(i);
            }

            // no Mac o destaque é a cor do app em uso: verde no Excel, azul no Word, laranja no PowerPoint
            Brush CorDoPrograma()
            {
                switch (Janelas.NomeDoProcesso(Win32.Pid(caixa)))
                {
                    case "excel": return Comum.Cor("#FF107C41");
                    case "winword": return Comum.Cor("#FF185ABD");
                    case "powerpnt": return Comum.Cor("#FFC43E1C");
                    default: return Comum.Cor("#FF007AFF");
                }
            }

            // ---------- exibição, pasta e recolher ----------
            static readonly string[][] Exibicoes = { new[] { "icones", "Ícones", "\uF0E2" }, new[] { "lista", "Lista", "\uE8FD" }, new[] { "colunas", "Colunas", null }, new[] { "galeria", "Galeria", "\uE8B9" } };

            void MostrarExibicao()
            {
                string g = Exibicoes.First(x => x[0] == f.ModoAtual)[2];
                var linha = (Panel)bExibir.Child;
                linha.Children.RemoveAt(0);
                linha.Children.Insert(0, g != null ? (UIElement)Glifo(g, 13) : new System.Windows.Shapes.Path   // o mesmo desenho do botão Colunas do Finder
                {
                    Data = Geometry.Parse("M1.5,1.5 H14.5 V12.5 H1.5 Z M5.8,1.5 V12.5 M10.2,1.5 V12.5"), Stroke = Rec("Texto"), StrokeThickness = 1.2, Width = 16, Height = 14, VerticalAlignment = VerticalAlignment.Center
                });
            }

            void MenuExibir()
            {
                var m = Menu(bExibir);
                foreach (var x in Exibicoes) { var ex = x; Opcao(m, "como " + ex[1], f.ModoAtual == ex[0], () => { f.TrocarModo(ex[0]); MostrarExibicao(); GravarPrefs(); }); }
                m.IsOpen = true;
            }

            static object ItemPasta(string p)
            {
                var t = new TextBlock { Text = Finder.NomeDe(p), VerticalAlignment = VerticalAlignment.Center, MaxWidth = 320, TextTrimming = TextTrimming.CharacterEllipsis };
                var l = Linha(new Image { Source = Finder.IconePasta(p, 16), Width = 16, Height = 16, Margin = new Thickness(0, 0, 8, 0) }, t);
                l.HorizontalAlignment = HorizontalAlignment.Left;
                return l;
            }

            // a pasta atual e as de cima até o disco; depois, os lugares de sempre (com o painel recolhido não há barra lateral)
            void MenuPasta()
            {
                var m = Menu(popPasta);
                string atual = f.Atual;
                if (atual != null && !Finder.EhVirtual(atual))
                {
                    for (var d = new DirectoryInfo(atual); d != null; d = d.Parent) { string p = d.FullName; Opcao(m, ItemPasta(p), p == atual, () => { if (p != f.Atual) f.Entrar(p); }); }
                    m.Items.Add(new Separator());
                }
                foreach (var l in Finder.Lugares()) { string p = l; if (!string.Equals(p, atual, StringComparison.OrdinalIgnoreCase)) Opcao(m, ItemPasta(p), false, () => f.Entrar(p)); }
                m.IsOpen = true;
            }

            void Recolher(bool sim)
            {
                if (sim == recolhido) return;
                recolhido = sim;
                var col = (ColumnDefinition)w.FindName("colLateral");
                var divisa = (UIElement)w.FindName("divisa");
                var vis = sim ? Visibility.Collapsed : Visibility.Visible;
                double cx = w.Left + w.Width / 2;
                if (sim)
                {
                    larguraCheia = w.Width; alturaCheia = w.Height; larguraLateral = col.Width.Value;
                    col.MinWidth = 0; col.Width = new GridLength(0);
                    w.MinWidth = 540; w.MinHeight = 0;
                    w.Width = 580; w.Height = AltNome + AltBarra + altFormato + AltRodape;
                }
                else
                {
                    col.Width = new GridLength(larguraLateral); col.MinWidth = 150;
                    w.Width = larguraCheia; w.Height = alturaCheia;
                    w.MinWidth = 720; w.MinHeight = 460;
                }
                if (!double.IsNaN(cx)) w.Left = cx - w.Width / 2;
                painelLateral.Visibility = divisa.Visibility = grupoEsq.Visibility = grupoBusca.Visibility = vis;
                rotuloOnde.Visibility = sim ? Visibility.Visible : Visibility.Collapsed;
                gradeSalvar.RowDefinitions[3].Height = sim ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
                setaRecolher.Text = sim ? "\uE70D" : "\uE70E";
            }

            void LerPrefs()
            {
                string modo = "colunas"; bool rec = false;
                try
                {
                    if (File.Exists(PrefsSalvar))
                    {
                        var p = File.ReadAllText(PrefsSalvar).Trim().Split('|');
                        if (Exibicoes.Any(x => x[0] == p[0])) modo = p[0];
                        rec = p.Length > 1 && p[1] == "1";
                    }
                }
                catch { }
                f.TrocarModo(modo); MostrarExibicao();
                Recolher(rec);
            }

            void GravarPrefs() { try { File.WriteAllText(PrefsSalvar, f.ModoAtual + "|" + (recolhido ? "1" : "0")); } catch { } }

            void CriarPasta()
            {
                if (!novaPasta.IsEnabled) return;
                f.CriarPasta(f.Atual);
                nome.Focus();
            }

            void AtualizarSalvar(bool real)
            {
                novaPasta.IsEnabled = real;
                textoPasta.Text = Finder.NomeDe(f.Atual);
                iconePasta.Source = real ? Finder.IconePasta(f.Atual, 16) : null;
                iconePasta.Visibility = real ? Visibility.Visible : Visibility.Collapsed;
            }

            // a caixa do Windows, já com o nome digitado (e a pasta, se mudou)
            void AbrirOpcoes()
            {
                if (respondido) return;
                string n = nome.Text.Trim();
                if (n.Length > 0 && ok.IsEnabled)
                    Escrever(Filho(caixa, "Edit", 1001), string.Equals(f.Atual, pastaInicial, StringComparison.OrdinalIgnoreCase) ? n : Path.Combine(PastaDoClicado() ?? f.Atual, n));
                UsarNativa();
            }

            // ---------- formatos (o ComboBox de tipos da caixa escondida) ----------
            void LerFormatos()
            {
                comboTipos = ComboDeTipos();
                if (comboTipos == IntPtr.Zero) return;
                int n = (int)SendMessage(comboTipos, 0x0146, IntPtr.Zero, (string)null);   // CB_GETCOUNT
                for (int i = 0; i < n; i++)
                {
                    int tam = (int)SendMessage(comboTipos, 0x0149, (IntPtr)i, (string)null);   // CB_GETLBTEXTLEN
                    if (tam < 0) { formatos.Clear(); return; }
                    var s = new StringBuilder(tam + 2);
                    SendMessage(comboTipos, 0x0148, (IntPtr)i, s);                             // CB_GETLBTEXT
                    formatos.Add(s.ToString());
                }
                formato = (int)SendMessage(comboTipos, 0x0147, IntPtr.Zero, (string)null);     // CB_GETCURSEL
                if (formato >= formatos.Count) formato = -1;
            }

            static string Bonito(string rotulo) { return rotulo.Contains("*.*") ? rotulo : rotulo.Replace("*.", "."); }

            // o vidro do MenuVidro com rolagem: o Excel tem quase 30 formatos
            const string MenuComRolagem = @"
<ControlTemplate TargetType='ContextMenu' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'>
  <Grid>
    <Border CornerRadius='16' BorderThickness='4' BorderBrush='{DynamicResource MvAro}' IsHitTestVisible='False'/>
    <Border CornerRadius='16' BorderThickness='1' BorderBrush='{DynamicResource MvBorda}' Background='{DynamicResource MvFundo}'>
      <ScrollViewer MaxHeight='440' Margin='8' Focusable='False' VerticalScrollBarVisibility='Auto' HorizontalScrollBarVisibility='Disabled'>
        <StackPanel IsItemsHost='True' KeyboardNavigation.DirectionalNavigation='Cycle'/></ScrollViewer>
    </Border>
  </Grid>
</ControlTemplate>";

            void MenuFormato()
            {
                var m = Menu(popFormato);
                m.Template = (ControlTemplate)System.Windows.Markup.XamlReader.Parse(MenuComRolagem);
                var rol = (ResourceDictionary)System.Windows.Markup.XamlReader.Parse("<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'><SolidColorBrush x:Key='TextoSec' Color='#FF8E8E93'/>" + Finder.Rolagem + "</ResourceDictionary>");
                rol.MergedDictionaries.Add(m.Resources); m.Resources = rol;   // o do MenuVidro é de todos os menus: entra dentro, sem ser alterado
                for (int i = 0; i < formatos.Count; i++) { int k = i; Opcao(m, new TextBlock { Text = Bonito(formatos[i]) }, i == formato, () => TrocarFormato(k)); }
                m.IsOpen = true;
            }

            void TrocarFormato(int i)
            {
                if (i == formato || respondido) return;
                var conhecidas = new HashSet<string>(formatos.SelectMany(x => ExtensoesDe(x)).Concat(extensoes), StringComparer.OrdinalIgnoreCase);
                SendMessage(comboTipos, 0x014E, (IntPtr)i, (string)null);   // CB_SETCURSEL não avisa ninguém: o aviso é o WM_COMMAND
                // só com o CBN_SELCHANGE (1) a caixa ignora a troca e grava no formato antigo; ela espera antes o CBN_SELENDOK (9)
                foreach (int aviso in new[] { 9, 1 })
                    Win32.PostMessage(Win32.GetAncestor(comboTipos, 1), 0x0111, (IntPtr)((aviso << 16) | (GetDlgCtrlID(comboTipos) & 0xFFFF)), comboTipos);
                formato = i; textoFormato.Text = Bonito(formatos[i]);
                Log("formato: " + formatos[i]);
                // o programa ainda vai trocar a extensão no campo dele; sem o padrão no rótulo, ela vem de lá
                var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                t.Tick += delegate
                {
                    t.Stop();
                    if (respondido || formato != i) return;
                    extensoes = ExtensoesDe(formatos[i]);
                    string la = Path.GetExtension(Texto(Filho(caixa, "Edit", 1001)));
                    if (extensoes.Count == 0 && la.Length > 0 && !formatos[i].Contains("*.*")) extensoes.Add(la);
                    string minha = Path.GetExtension(nome.Text);
                    if (extensoes.Count > 0 && conhecidas.Contains(minha) && !extensoes.Contains(minha, StringComparer.OrdinalIgnoreCase))
                        nome.Text = nome.Text.Substring(0, nome.Text.Length - minha.Length) + extensoes[0];
                };
                t.Start();
            }
        }
    }
}
