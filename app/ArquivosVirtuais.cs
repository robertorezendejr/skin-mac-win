// Arquivos "virtuais" soltos de outro programa: anexos do Outlook, e-mails (.msg), arquivos de dentro de um .zip etc.
// Esses programas não mandam caminhos (FileDrop): mandam a lista de nomes em FileGroupDescriptorW e o conteúdo de
// cada um em FileContents, pedido item a item pelo índice (lindex). O WPF só sabe ler o item 0, por isso aqui se
// fala COM direto com o IDataObject de quem arrastou.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Windows;
using ComDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace MacSkin
{
    static class ArquivosVirtuais
    {
        const string Descritor = "FileGroupDescriptorW", Conteudo = "FileContents";

        public static bool Tem(System.Windows.IDataObject d)
        {
            try { return d.GetDataPresent(Descritor) && d.GetDataPresent(Conteudo) && d is ComDataObject; }
            catch { return false; }
        }

        // grava os arquivos numa pasta temporária nova e devolve os itens do primeiro nível (arquivos ou pastas) para
        // quem chamou mover para o destino; tem de rodar dentro do Drop, enquanto o objeto de quem arrastou ainda vale
        public static List<string> Extrair(System.Windows.IDataObject d, out string pastaTemp)
        {
            pastaTemp = Path.Combine(Path.GetTempPath(), "MacSkin-soltar", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(pastaTemp);
            var com = (ComDataObject)d;
            var ms = d.GetData(Descritor) as MemoryStream;
            if (ms == null) return new List<string>();
            byte[] b = ms.ToArray();
            int n = BitConverter.ToInt32(b, 0);
            const int Tam = 592;   // sizeof(FILEDESCRIPTORW)
            short cf = (short)DataFormats.GetDataFormat(Conteudo).Id;
            var topo = new List<string>();
            for (int i = 0; i < n && 4 + (i + 1) * Tam <= b.Length; i++)
            {
                int o = 4 + i * Tam;
                uint flags = BitConverter.ToUInt32(b, o);
                uint atrib = BitConverter.ToUInt32(b, o + 36);
                long escrita = BitConverter.ToInt64(b, o + 60);
                string nome = System.Text.Encoding.Unicode.GetString(b, o + 72, 520);
                int fim = nome.IndexOf('\0'); if (fim >= 0) nome = nome.Substring(0, fim);
                string rel = Limpo(nome);
                if (rel.Length == 0) continue;
                string alvo = Path.Combine(pastaTemp, rel);
                string primeiro = Path.Combine(pastaTemp, rel.Split('\\')[0]);
                if (!topo.Contains(primeiro, StringComparer.OrdinalIgnoreCase)) topo.Add(primeiro);

                bool pasta = (flags & 0x4) != 0 && (atrib & 0x10) != 0;   // FD_ATTRIBUTES + FILE_ATTRIBUTE_DIRECTORY
                if (pasta) { Directory.CreateDirectory(alvo); continue; }
                Directory.CreateDirectory(Path.GetDirectoryName(alvo));
                Gravar(com, cf, i, alvo);
                if ((flags & 0x20) != 0 && escrita > 0)   // FD_WRITESTIME: mantém a data do anexo
                    try { File.SetLastWriteTimeUtc(alvo, DateTime.FromFileTimeUtc(escrita)); } catch { }
            }
            return topo.Where(p => File.Exists(p) || Directory.Exists(p)).ToList();
        }

        // nome relativo seguro: sem caracteres proibidos, sem subir de pasta, sem caminho absoluto
        static string Limpo(string nome)
        {
            var partes = nome.Replace('/', '\\').Split('\\')
                .Select(p => new string(p.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray()).Trim().TrimEnd('.'))
                .Where(p => p.Length > 0 && p != "." && p != "..");
            return string.Join("\\", partes);
        }

        static void Gravar(ComDataObject com, short cf, int indice, string alvo)
        {
            var fmt = new FORMATETC { cfFormat = cf, dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = indice, ptd = IntPtr.Zero, tymed = TYMED.TYMED_ISTREAM | TYMED.TYMED_HGLOBAL | TYMED.TYMED_ISTORAGE };
            STGMEDIUM m;
            com.GetData(ref fmt, out m);
            try
            {
                if (m.tymed == TYMED.TYMED_ISTREAM)
                {
                    var s = (IStream)Marshal.GetObjectForIUnknown(m.unionmember);
                    try
                    {
                        var buf = new byte[1 << 16];
                        IntPtr pLidos = Marshal.AllocCoTaskMem(4);
                        try
                        {
                            using (var f = File.Create(alvo))
                                while (true)
                                {
                                    s.Read(buf, buf.Length, pLidos);
                                    int lidos = Marshal.ReadInt32(pLidos);
                                    if (lidos <= 0) break;
                                    f.Write(buf, 0, lidos);
                                }
                        }
                        finally { Marshal.FreeCoTaskMem(pLidos); }
                    }
                    finally { Marshal.ReleaseComObject(s); }
                }
                else if (m.tymed == TYMED.TYMED_HGLOBAL)
                {
                    IntPtr p = GlobalLock(m.unionmember);
                    try
                    {
                        var dados = new byte[(int)GlobalSize(m.unionmember).ToUInt64()];
                        Marshal.Copy(p, dados, 0, dados.Length);
                        File.WriteAllBytes(alvo, dados);
                    }
                    finally { GlobalUnlock(m.unionmember); }
                }
                else if (m.tymed == TYMED.TYMED_ISTORAGE)   // e-mail do Outlook (.msg) vem como armazenamento composto
                {
                    var origem = (IStorage)Marshal.GetObjectForIUnknown(m.unionmember);
                    IStorage novo;
                    Marshal.ThrowExceptionForHR(StgCreateDocfile(alvo, 0x1012, 0, out novo));   // CREATE | READWRITE | SHARE_EXCLUSIVE
                    try { origem.CopyTo(0, IntPtr.Zero, IntPtr.Zero, novo); novo.Commit(0); }
                    finally { Marshal.ReleaseComObject(novo); Marshal.ReleaseComObject(origem); }
                }
                else throw new IOException("Formato de conteúdo não suportado: " + m.tymed);
            }
            finally { ReleaseStgMedium(ref m); }
        }

        [ComImport, Guid("0000000B-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IStorage
        {
            void CreateStream(); void OpenStream(); void CreateStorage(); void OpenStorage();
            void CopyTo(uint ciidExclude, IntPtr rgiidExclude, IntPtr snbExclude, IStorage pstgDest);
            void MoveElementTo();
            void Commit(uint grfCommitFlags);
        }

        [DllImport("ole32.dll", CharSet = CharSet.Unicode)] static extern int StgCreateDocfile(string nome, uint modo, uint reservado, out IStorage stg);
        [DllImport("ole32.dll")] static extern void ReleaseStgMedium(ref STGMEDIUM m);
        [DllImport("kernel32.dll")] static extern IntPtr GlobalLock(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool GlobalUnlock(IntPtr h);
        [DllImport("kernel32.dll")] static extern UIntPtr GlobalSize(IntPtr h);
    }
}
