using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using SaruTask;

internal static class WorkingFolderTests
{
    private static int assertions;
    private static void Check(bool condition, string name) { if (!condition) throw new Exception(name); assertions++; Console.WriteLine("PASS " + name); }
    private static void Reject(Action action, string name) { bool rejected = false; try { action(); } catch (InvalidDataException) { rejected = true; } catch (IOException) { rejected = true; } Check(rejected, name); }
    private static SearchEntry Markdown(string directory, string name, string body)
    {
        string path = Path.Combine(directory, name);
        File.WriteAllText(path, body);
        return new SearchEntry { FullPath = path, Name = name, Parent = directory };
    }
    private static string Metadata(string folder) { return "---\nmaterials_folder: " + folder + "\n---\n# Body\n"; }

    private static int Main()
    {
        string temp = Path.Combine(Path.GetTempPath(), "SaruTask-working-" + Guid.NewGuid().ToString("N"));
        string root = Path.Combine(temp, "work");
        string sources = Path.Combine(temp, "sources");
        string junction = Path.Combine(root, "2026-999_リンク");
        try
        {
            Directory.CreateDirectory(sources);
            Check(WorkingFolderService.DefaultRoot == Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "!!!重要なフォルダ", "!2026業務", "01_active"), "working folder default matches the requested desktop root");
            var entry = Markdown(sources, "2026-093_情シス教務_情報社会と工学倫理.md", Metadata("2026-093_情シス教務_令和9年度招へい教員手続き"));
            string expected = Path.Combine(root, "2026-093_情シス教務_令和9年度招へい教員手続き");
            Check(WorkingFolderService.EnsureFolder(entry, root) == expected && Directory.Exists(expected), "materials metadata creates the folder instead of using the different Markdown title");
            File.WriteAllText(Path.Combine(expected, "preserved.txt"), "keep");
            Check(WorkingFolderService.EnsureFolder(entry, root) == expected && File.ReadAllText(Path.Combine(expected, "preserved.txt")) == "keep" && Directory.GetDirectories(root).Length == 1, "reopening reuses the folder and preserves existing files");
            entry.IsIcho = true; entry.IchoUrl = "https://icho2-my.sharepoint.com/my?id=ignored";
            Check(WorkingFolderService.EnsureFolder(entry, root) == expected, "icho item resolves from its backing Markdown to the same working folder");
            entry = Markdown(sources, "2026-040_別名.markdown", "# 2026-040\n\nonedrive_folder: OneDrive/2026_業務/01_案件/active/2026-040_情シス教務_情報社会と工学倫理\n\n---\n");
            expected = Path.Combine(root, "2026-040_情シス教務_情報社会と工学倫理");
            Directory.CreateDirectory(expected);
            Check(WorkingFolderService.EnsureFolder(entry, root) == expected, "legacy OneDrive metadata opens the corresponding existing folder");
            entry = Markdown(sources, "2026-106_情報シスコース.md", "---\nmaterials_folder:\nonedrive_folder:\n---\n");
            expected = Path.Combine(root, "2026-106_情報シスコース");
            Check(WorkingFolderService.EnsureFolder(entry, root) == expected && Directory.Exists(expected), "empty metadata creates a folder named from the Markdown stem");
            entry = Markdown(sources, "2026-107_専攻長_新しい案件.markdown", "# Case\n");
            expected = Path.Combine(root, "2026-107 既存の資料");
            Directory.CreateDirectory(expected);
            Check(WorkingFolderService.EnsureFolder(entry, root) == expected && !Directory.Exists(Path.Combine(root, "2026-107_専攻長_新しい案件")), "a unique case ID reuses the existing space-separated folder name");
            entry = Markdown(sources, "2026-099_追加案件.md", Metadata("2026-012_CRONOS/20261119_メンバー追加"));
            expected = Path.Combine(root, "2026-012 改名されたCRONOS", "20261119_メンバー追加");
            Directory.CreateDirectory(Path.GetDirectoryName(expected));
            Check(WorkingFolderService.EnsureFolder(entry, root) == expected && Directory.Exists(expected), "metadata subpath and referenced case ID survive reuse of a renamed base folder");
            Directory.CreateDirectory(Path.Combine(root, "2026-107_第二候補"));
            entry = Markdown(sources, "2026-107_別名.md", "# Case\n");
            int count = Directory.GetDirectories(root).Length;
            Reject(() => WorkingFolderService.EnsureFolder(entry, root), "ambiguous case ID is rejected rather than opening an arbitrary folder");
            Check(Directory.GetDirectories(root).Length == count, "ambiguous mapping creates no extra folder");
            File.WriteAllText(entry.FullPath, Metadata("2026-107_第二候補"));
            Check(WorkingFolderService.EnsureFolder(entry, root) == Path.Combine(root, "2026-107_第二候補"), "an exact metadata target resolves an otherwise ambiguous ID");
            entry = Markdown(sources, "2026-108_新規.md", "# Case\n");
            Directory.CreateDirectory(Path.Combine(root, "2026-1080_別ID"));
            expected = Path.Combine(root, "2026-108_新規");
            Check(WorkingFolderService.EnsureFolder(entry, root) == expected, "case ID matching does not mistake a longer numeric prefix for the same ID");
            var selected = new SearchEntry { IsDirectory = true, FullPath = expected };
            Check(WorkingFolderService.EnsureFolder(selected, root) == expected, "a directory already under the working root opens directly");
            entry = Markdown(expected, "メモ.md", "# A note\n");
            Check(WorkingFolderService.EnsureFolder(entry, root) == expected, "Markdown already inside a working folder opens its containing folder");
            entry = Markdown(sources, "メモ.md", "# A note\n");
            Check(WorkingFolderService.EnsureFolder(entry, root) == Path.Combine(root, "メモ"), "ordinary Markdown without metadata has a safe stem fallback");
            string external = Path.Combine(temp, "external folder"); Directory.CreateDirectory(external);
            selected = new SearchEntry { IsDirectory = true, FullPath = external };
            Check(WorkingFolderService.EnsureFolder(selected, root) == Path.Combine(root, "external folder"), "an external folder selection maps into the requested root");
            string sibling = root + "-sibling"; Directory.CreateDirectory(sibling);
            selected = new SearchEntry { IsDirectory = true, FullPath = sibling };
            Check(WorkingFolderService.EnsureFolder(selected, root) == Path.Combine(root, "work-sibling"), "a sibling sharing the root prefix is not treated as inside the root");
            entry = Markdown(sources, "2026-109_衝突.md", "# Case\n");
            string collision = Path.Combine(root, "2026-109_衝突"); File.WriteAllText(collision, "keep file");
            Reject(() => WorkingFolderService.EnsureFolder(entry, root), "a file at the target path is never replaced by a directory");
            Check(File.ReadAllText(collision) == "keep file", "target file is preserved after a failed create");
            foreach (string invalid in new[] { "../escape", "/2026-110_絶対", "C:\\2026-110_絶対", "2026-110_資料/../escape", "2026-110_資料/NUL.txt", "2026-110_資料/COM1", "2026-110_資料/子.", "2026-110_資料//子" })
            {
                entry = Markdown(sources, "2026-110_不正.md", Metadata(invalid));
                Reject(() => WorkingFolderService.EnsureFolder(entry, root), "unsafe metadata rejected without filename fallback: " + invalid);
            }
            Check(!Directory.Exists(Path.Combine(root, "2026-110_不正")) && !Directory.Exists(Path.Combine(temp, "escape")), "invalid metadata creates neither a fallback folder nor an outside folder");
            entry = Markdown(sources, "2026-111_不完全.md", "---\nmaterials_folder: 2026-111_資料\n");
            Reject(() => WorkingFolderService.EnsureFolder(entry, root), "incomplete metadata does not silently create a different folder");
            Check(IchoLink.FromMarkdown(entry.FullPath, CancellationToken.None) == null, "shared metadata extraction preserves icho rejection behavior");
            string outside = Path.Combine(temp, "outside"); Directory.CreateDirectory(outside);
            using (var process = Process.Start(new ProcessStartInfo("cmd.exe", "/c mklink /J \"" + junction + "\" \"" + outside + "\"") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true }))
            {
                string output = process.StandardOutput.ReadToEnd() + process.StandardError.ReadToEnd(); process.WaitForExit();
                if (process.ExitCode != 0) throw new Exception("Junction fixture creation failed: " + output);
            }
            entry = Markdown(sources, "2026-999_リンク.md", Metadata("2026-999_リンク/作成禁止"));
            Reject(() => WorkingFolderService.EnsureFolder(entry, root), "junction traversal is rejected before creating outside the root");
            Check(!Directory.Exists(Path.Combine(outside, "作成禁止")), "junction target remains unchanged");
            selected = new SearchEntry { IsDirectory = true, FullPath = junction };
            Reject(() => WorkingFolderService.EnsureFolder(selected, root), "direct selection of a junction is also rejected");
            Console.WriteLine(assertions + " working folder assertions passed."); return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally
        {
            if (Directory.Exists(junction)) Directory.Delete(junction);
            if (Directory.Exists(temp)) Directory.Delete(temp, true);
        }
    }
}
