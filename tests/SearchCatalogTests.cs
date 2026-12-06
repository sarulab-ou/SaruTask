using System;
using System.IO;
using System.Linq;
using System.Threading;
using SaruTask;

internal static class SearchCatalogTests
{
    private static int assertions;
    private static void Check(bool value, string name) { if (!value) throw new Exception(name); assertions++; Console.WriteLine("PASS " + name); }
    private static int Main()
    {
        string temp = Path.Combine(Path.GetTempPath(), "SaruTask-tests-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(temp, "2026_博士審査", "深い階層"));
            File.WriteAllText(Path.Combine(temp, "2026_博士審査.md"), "本文専用キーワード");
            File.WriteAllText(Path.Combine(temp, "FULLWIDTH_ＡＢＣ.MD"), "");
            File.WriteAllText(Path.Combine(temp, "notes.markdown"), "");
            File.WriteAllText(Path.Combine(temp, "ignore.txt"), "");
            File.WriteAllText(Path.Combine(temp, "2026_博士審査", "nested.md"), "");
            File.WriteAllText(Path.Combine(temp, "2026_博士審査", "深い階層", "deep.md"), "");
            var shallow = SearchCatalog.Scan(new[] { temp }, false, CancellationToken.None);
            Check(shallow.Entries.Count == 4, "default scope contains only immediate folders and Markdown");
            Check(shallow.Warnings.Count == 0, "readable roots have no warnings");
            Check(shallow.Entries.Count(x => SearchCatalog.Matches(x, SearchCatalog.Tokens("博士"))) == 2, "Japanese substring matches both folder and Markdown");
            Check(shallow.Entries.Count(x => SearchCatalog.Matches(x, SearchCatalog.Tokens("2026 審査"))) == 2, "space-separated terms use AND");
            Check(shallow.Entries.Count(x => SearchCatalog.Matches(x, SearchCatalog.Tokens("abc"))) == 1, "case and full-width characters normalized");
            Check(shallow.Entries.All(x => SearchCatalog.Matches(x, SearchCatalog.Tokens("  \t"))), "empty query shows all entries");
            Check(!shallow.Entries.Any(x => SearchCatalog.Matches(x, SearchCatalog.Tokens("本文専用"))), "file contents are not searched");
            var recursive = SearchCatalog.Scan(new[] { temp, Path.Combine(temp, "2026_博士審査") }, true, CancellationToken.None);
            Check(recursive.Entries.Count == 7, "recursive scope and overlapping roots deduplicate entries");
            var missing = SearchCatalog.Scan(new[] { Path.Combine(temp, "missing"), temp }, false, CancellationToken.None);
            Check(missing.Warnings.Count == 1 && missing.Entries.Count == 4, "missing root reports a warning without losing other roots");
            File.Move(Path.Combine(temp, "notes.markdown"), Path.Combine(temp, "renamed.md"));
            var refreshed = SearchCatalog.Scan(new[] { temp }, false, CancellationToken.None);
            Check(refreshed.Entries.Any(x => x.Name == "renamed.md") && !refreshed.Entries.Any(x => x.Name == "notes.markdown"), "refresh reflects renames");
            bool cancelled = false;
            try { SearchCatalog.Scan(new[] { temp }, true, new CancellationToken(true)); } catch (OperationCanceledException) { cancelled = true; }
            Check(cancelled, "scan cancellation is honored");
            Check(AppSettings.Defaults().Roots.Count == 2, "two requested default roots");
            string ichoRoot = Path.Combine(temp, "icho-catalog");
            Directory.CreateDirectory(ichoRoot);
            Directory.CreateDirectory(Path.Combine(ichoRoot, "2026-004_資料フォルダ"));
            string markdown = Path.Combine(ichoRoot, "2026-004_専攻長_案件.md");
            File.WriteAllText(markdown, "---\nmaterials_folder: 2026-004_旧長谷川研後任人事検討\n---\n本文");
            File.WriteAllText(Path.Combine(ichoRoot, "notes.markdown"), "# Notes\n");
            var linked = SearchCatalog.Scan(new[] { ichoRoot }, false, CancellationToken.None);
            var localEntry = linked.Entries.Single(x => x.FullPath == markdown && !x.IsIcho);
            var ichoEntry = linked.Entries.Single(x => x.FullPath == markdown && x.IsIcho);
            Check(linked.Entries.Count == 4 && localEntry.Kind == "Markdown" && ichoEntry.Kind == "icho", "scan adds an independent icho item alongside its source Markdown");
            Check(ichoEntry.Name == "2026-004_専攻長_案件" && ichoEntry.IchoUrl == IchoLink.FromMarkdown(markdown, CancellationToken.None), "icho item uses the source name without extension and its metadata-derived URL");
            Check(localEntry.Identity != ichoEntry.Identity && localEntry.FullPath == ichoEntry.FullPath, "local and icho items have distinct identities and share the backing Markdown path");
            Check(localEntry.TargetPath == markdown && ichoEntry.TargetPath == ichoEntry.IchoUrl && !ichoEntry.IsDirectory, "local and icho items expose their respective open targets");
            Check(linked.Entries.Count(x => SearchCatalog.Matches(x, SearchCatalog.Tokens("2026 専攻長"))) == 2, "task-name search finds both Markdown and icho items");
            Check(linked.Entries.Where(x => x.FullPath != markdown).All(x => x.IchoUrl == null), "folders and Markdown without metadata have no icho URL");
            var overlapping = SearchCatalog.Scan(new[] { temp, ichoRoot, ichoRoot }, true, CancellationToken.None);
            Check(overlapping.Entries.Count(x => x.FullPath == markdown) == 2 && overlapping.Entries.Select(x => x.Identity).Distinct(StringComparer.OrdinalIgnoreCase).Count() == overlapping.Entries.Count,
                "overlapping roots do not duplicate local or icho identities");
            using (var locked = new FileStream(markdown, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                var unreadable = SearchCatalog.Scan(new[] { ichoRoot }, false, CancellationToken.None);
                Check(unreadable.Entries.Count == 3 && unreadable.Entries.Single(x => x.FullPath == markdown).IchoUrl == null, "unreadable metadata does not remove the Markdown result");
                Check(unreadable.Warnings.Count == 1 && unreadable.Warnings[0].Contains("icho"), "unreadable metadata reports an icho warning");
            }
            string secondMarkdown = Path.Combine(ichoRoot, "2026-004_別の記録.md");
            File.Copy(markdown, secondMarkdown);
            var sameTarget = SearchCatalog.Scan(new[] { ichoRoot }, false, CancellationToken.None);
            Check(sameTarget.Entries.Count(x => x.IsIcho) == 2 && sameTarget.Entries.Where(x => x.IsIcho).Select(x => x.Identity).Distinct().Count() == 2,
                "different Markdown sources pointing to the same URL retain distinct icho identities");
            File.WriteAllText(markdown, "---\nmaterials_folder:\n---\n本文");
            var removedLink = SearchCatalog.Scan(new[] { ichoRoot }, false, CancellationToken.None);
            Check(removedLink.Entries.Count(x => x.FullPath == markdown) == 1 && removedLink.Entries.Single(x => x.FullPath == markdown).Kind == "Markdown",
                "removing folder metadata removes only the generated icho item");
            Console.WriteLine(assertions + " assertions passed."); return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
    }
}
