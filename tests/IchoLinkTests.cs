using System;
using System.IO;
using System.Threading;
using SaruTask;

internal static class IchoLinkTests
{
    private static int assertions;
    private const string BasePath = "/personal/u067239a_icho2_osaka-u_ac_jp/Documents/!学内業務/";
    private static void Check(bool value, string name) { if (!value) throw new Exception(name); assertions++; Console.WriteLine("PASS " + name); }
    private static string Link(string path, string text) { File.WriteAllText(path, text); return IchoLink.FromMarkdown(path, CancellationToken.None); }
    private static string Target(string link)
    {
        if (link == null) return null;
        var uri = new Uri(link);
        string query = uri.Query.Substring(1);
        foreach (string field in query.Split('&')) if (field.StartsWith("id=", StringComparison.Ordinal)) return Uri.UnescapeDataString(field.Substring(3));
        return null;
    }
    private static int Main()
    {
        string temp = Path.Combine(Path.GetTempPath(), "SaruTask-icho-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(temp);
            string file = Path.Combine(temp, "2026-004_専攻長_旧長谷川研後任人事検討.md");
            string link = Link(file, "---\nid: 2026-004\nonedrive_folder: OneDrive/2026_業務/01_案件/active/2026-004_古い名前\nmaterials_folder: 2026-004_旧長谷川研後任人事検討\n---\n# 本文");
            Check(Target(link) == BasePath + "2026年度/2026-004_旧長谷川研後任人事検討", "sample 004 uses materials folder instead of Markdown filename or old folder");
            Check(new Uri(link).Host == "icho2-my.sharepoint.com" && link.EndsWith("&viewid=3826c9b0-7af4-49f7-b110-779ec85ff3f8", StringComparison.Ordinal), "link uses the supplied SharePoint site and view");
            link = Link(file, "# 2026-041 確率統計\n\nstatus: closed\nrole: 本人\n\nonedrive_folder: OneDrive/2026_業務/01_案件/active/2026-041_確率統計\n\n---\n## 要約");
            Check(Target(link) == BasePath + "2026年度/2026-041_確率統計", "sample 041 legacy header extracts the case folder");
            link = Link(file, "# 2026-046 備品シール作成\n\nonedrive_folder: OneDrive/2026_業務/01_案件/archive/2026-046_備品シール作成\n\n---\n");
            Check(Target(link) == BasePath + "2026年度/2026-046_備品シール作成", "legacy archive folder keeps the original case location");
            link = Link(file, "---\nmaterials_folder: 2026-012_CRONOS/20261119_メンバー追加\n---\n");
            Check(Target(link) == BasePath + "2026年度/2026-012_CRONOS/20261119_メンバー追加", "explicit materials subfolder in another case is preserved");
            link = Link(file, "---\nmaterials_folder: 2027-074 起業\n---\n");
            Check(Target(link) == BasePath + "2027年度/2027-074 起業", "space-separated case name and year come from metadata");
            link = Link(file, "---\nmaterials_folder: '2026-004_日本語 # & % + =''資料'\n---\n");
            Check(Target(link) == BasePath + "2026年度/2026-004_日本語 # & % + ='資料" && new Uri(link).Fragment.Length == 0 && link.Contains("%26") && link.Contains("%25"), "quoted Japanese names and query punctuation round-trip safely");
            link = Link(file, "---\nmaterials_folder: \"2026-004_資料\\子資料\"\n---\n");
            Check(Target(link) == BasePath + "2026年度/2026-004_資料/子資料", "Windows separators and simple double quotes are supported");
            link = Link(file, "---\nmaterials_folder: `2026-004_資料`\n---\n");
            Check(Target(link) == BasePath + "2026年度/2026-004_資料", "backtick-wrapped folder names are supported");
            link = Link(file, "---\nmaterials_folder:\nonedrive_folder: OneDrive/2026_業務/01_案件/active/2026-004_資料\n---\n");
            Check(Target(link) == BasePath + "2026年度/2026-004_資料", "empty materials folder falls back to legacy metadata");
            Check(Link(file, "# 本文\n\n資料をここに記載\nmaterials_folder: 2026-004_誤検出\n") == null, "body prose is not interpreted as a metadata header");
            Check(Link(file, "---\nid: 2026-004\n---\nmaterials_folder: 2026-004_誤検出\n") == null, "metadata-like body text after front matter is ignored");
            Check(Link(file, "# タイトル\n\n```yaml\nmaterials_folder: 2026-004_誤検出\n```\n") == null, "fenced examples in the body are ignored");
            Check(Link(file, "# 2026-004_資料\n") == null, "filename and title alone do not guess a link");
            Check(Link(file, "---\nmaterials_folder: 2026-004_資料\n") == null, "unterminated front matter is rejected");
            Check(Link(file, "---\nmaterials_folder: 2026-004_資料\nmaterials_folder: 2026-004_別資料\n---\n") == null, "ambiguous duplicate fields are rejected");
            string[] invalid = { "../2026-004_資料", "/2026-004_資料", "https://example.com/2026-004_資料", "2026-004_資料/../別資料", "2026-004_資料//別資料", "資料", "2026-004_資料:別名", "'2026-004_資料" };
            foreach (string folder in invalid) Check(Link(file, "---\nmaterials_folder: " + folder + "\n---\n") == null, "invalid folder rejected: " + folder);
            Check(Link(file, "---\nmaterials_folder: ../invalid\nonedrive_folder: OneDrive/2026_業務/01_案件/active/2026-004_資料\n---\n") == null, "invalid explicit materials folder does not silently use a stale fallback");
            Check(Link(file, "---\n" + new string('x', 40000) + "\nmaterials_folder: 2026-004_資料\n---\n") == null, "metadata read is bounded for oversized lines");
            bool cancelled = false;
            try { IchoLink.FromMarkdown(file, new CancellationToken(true)); } catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled, "cancellation is honored before reading metadata");
            bool ioFailed = false;
            try { IchoLink.FromMarkdown(Path.Combine(temp, "missing.md"), CancellationToken.None); } catch (FileNotFoundException) { ioFailed = true; }
            Check(ioFailed, "read failures are available to the catalog warning handler");
            Console.WriteLine(assertions + " icho assertions passed."); return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
    }
}
