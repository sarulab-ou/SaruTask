using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;
using SaruTask;

internal static class MainFormTests
{
    private static int assertions;
    private static T Field<T>(object owner, string name) { return (T)owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(owner); }
    private static void PressFormKey(Form form, Keys key) { typeof(Control).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(form, new object[] { new KeyEventArgs(key) }); }
    private static void PressEditorKey(DataGridView grid, Keys key) { grid.GetType().GetMethod("ProcessDialogKey", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(grid, new object[] { key }); }
    private static KeyEventArgs PressControlKey(Control control, Keys key)
    {
        var args = new KeyEventArgs(key);
        typeof(Control).GetMethod("OnKeyDown", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(control, new object[] { args });
        return args;
    }
    private static void DoubleClickCurrent(DataGridView grid)
    {
        typeof(DataGridView).GetMethod("OnCellDoubleClick", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(grid,
            new object[] { new DataGridViewCellEventArgs(0, grid.CurrentRow.Index) });
    }
    private static DataGridViewRow IchoRow(DataGridView grid) { return System.Linq.Enumerable.Single(System.Linq.Enumerable.Cast<DataGridViewRow>(grid.Rows), row => ((SearchEntry)row.Tag).IsIcho); }
    private static DataGridViewRow MarkdownRow(DataGridView grid, string path) { return System.Linq.Enumerable.Single(System.Linq.Enumerable.Cast<DataGridViewRow>(grid.Rows), row => !((SearchEntry)row.Tag).IsIcho && ((SearchEntry)row.Tag).FullPath == path); }
    private static void RefreshContextMenu(DataGridView grid)
    {
        typeof(ToolStripDropDown).GetMethod("OnOpening", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(grid.ContextMenuStrip,
            new object[] { new System.ComponentModel.CancelEventArgs() });
    }
    private static void OpenAndCloseContextMenu(DataGridView grid)
    {
        grid.ContextMenuStrip.Show(grid, new System.Drawing.Point(5, 5));
        Application.DoEvents();
        grid.ContextMenuStrip.Close();
        Application.DoEvents();
    }
    private static ToolStripItem MenuItem(DataGridView grid, string text)
    {
        return System.Linq.Enumerable.Single(System.Linq.Enumerable.Cast<ToolStripItem>(grid.ContextMenuStrip.Items), x => x.Text == text);
    }
    private static bool HasAccessibleValue(AccessibleObject node, string value, int depth)
    {
        if (node.Value == value) return true;
        if (depth == 0) return false;
        int count = Math.Min(200, node.GetChildCount());
        for (int i = 0; i < count; i++)
        {
            var child = node.GetChild(i);
            if (child != null && HasAccessibleValue(child, value, depth - 1)) return true;
        }
        return false;
    }
    private static void Check(bool condition, string name) { if (!condition) throw new Exception(name); assertions++; Console.WriteLine("PASS " + name); }
    private static void Until(Func<bool> condition)
    {
        var watch = Stopwatch.StartNew();
        while (!condition()) { if (watch.ElapsedMilliseconds > 8000) throw new Exception("Timed out waiting for UI update"); Application.DoEvents(); Thread.Sleep(20); }
        Application.DoEvents();
    }

    [STAThread]
    private static int Main()
    {
        string temp = Path.Combine(Path.GetTempPath(), "SaruTask-ui-" + Guid.NewGuid().ToString("N"));
        try
        {
            Application.EnableVisualStyles();
            Directory.CreateDirectory(Path.Combine(temp, "子フォルダ"));
            File.WriteAllText(Path.Combine(temp, "タスク.md"), "");
            File.WriteAllText(Path.Combine(temp, "子フォルダ", "nested.md"), "");
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
            using (var form = new MainForm(new AppSettings { Roots = new System.Collections.Generic.List<string> { temp } }, true, signal, null))
            {
                form.Show();
                var list = Field<DataGridView>(form, "results"); var search = Field<TextBox>(form, "search"); var recursive = Field<CheckBox>(form, "recursive");
                Until(() => list.Rows.Count == 2 && !Field<bool>(form, "scanning"));
                Check(!recursive.Checked && !form.Visible, "background startup is shallow and hidden");
                Check(HasAccessibleValue(list.AccessibilityObject, "タスク.md", 3), "screen readers can read result values");
                Check(form.MainMenuStrip != null && System.Linq.Enumerable.Any(System.Linq.Enumerable.Cast<ToolStripMenuItem>(form.MainMenuStrip.Items), x => x.Text == "ヘルプ(&H)"), "Help menu exposes Alt+H access key");
                var help = System.Linq.Enumerable.Single(System.Linq.Enumerable.Cast<ToolStripMenuItem>(form.MainMenuStrip.Items), x => x.Text == "ヘルプ(&H)");
                Check(help.DropDownItems.Count == 2 && help.DropDownItems[0].Text == "更新(&U)…" && help.DropDownItems[1].Text == "バージョン(&A)…", "Help menu contains update and version actions");
                File.WriteAllText(Path.Combine(temp, "追加.md"), "");
                Until(() => list.Rows.Count == 3);
                Check(list.Rows.Count == 3, "filesystem watcher automatically picks up a new Markdown");
                File.Move(Path.Combine(temp, "追加.md"), Path.Combine(temp, "変更.md"));
                Until(() => System.Linq.Enumerable.Any(System.Linq.Enumerable.Cast<DataGridViewRow>(list.Rows), x => Convert.ToString(x.Cells[0].Value) == "変更.md"));
                Check(list.Rows.Count == 3, "filesystem watcher reflects rename without duplicates");
                recursive.Checked = true;
                Until(() => list.Rows.Count == 4 && !Field<bool>(form, "scanning"));
                Check(list.Rows.Count == 4, "recursive toggle updates actual UI results");
                search.Text = "nested";
                Check(list.Rows.Count == 1 && Convert.ToString(list.Rows[0].Cells[0].Value) == "nested.md", "typing filters UI results immediately");
                Check(HasAccessibleValue(list.AccessibilityObject, "nested.md", 3) && !HasAccessibleValue(list.AccessibilityObject, "タスク.md", 3), "screen reader values follow filtering without stale results");
                search.Text = "zz-no-match";
                Check(list.Rows.Count == 0, "no-match state clears previous results");
                PressFormKey(form, Keys.F2);
                Check(!list.IsCurrentCellInEditMode, "F2 with no selected result does nothing");
                search.Text = "タスク"; form.BringToFrontForSearch();
                PressFormKey(form, Keys.F2);
                var editor = list.EditingControl as TextBox;
                Check(editor != null && editor.SelectedText == "タスク", "F2 edits the selected name with the file extension excluded from selection");
                editor.Text = "タスク変更.md";
                File.WriteAllText(Path.Combine(temp, "編集中の追加.md"), "");
                var editingWatch = Stopwatch.StartNew(); Until(() => editingWatch.ElapsedMilliseconds > 550);
                Check(list.IsCurrentCellInEditMode && ReferenceEquals(editor, list.EditingControl) && editor.Text == "タスク変更.md", "watcher refresh cannot interrupt an active rename");
                PressEditorKey(list, Keys.Enter);
                Until(() => !Field<bool>(form, "scanning") && list.Rows.Count == 1 && Convert.ToString(list.Rows[0].Cells[0].Value) == "タスク変更.md");
                Check(File.Exists(Path.Combine(temp, "タスク変更.md")) && !File.Exists(Path.Combine(temp, "タスク.md")), "Enter commits the rename on disk and refreshes the list");
                Check(((SearchEntry)list.CurrentRow.Tag).FullPath == Path.Combine(temp, "タスク変更.md"), "renamed item remains selected after refresh");
                PressFormKey(form, Keys.F2); ((TextBox)list.EditingControl).Text = "取り消し.md";
                PressFormKey(form, Keys.Escape);
                Check(!list.IsCurrentCellInEditMode && form.Visible && File.Exists(Path.Combine(temp, "タスク変更.md")) && !File.Exists(Path.Combine(temp, "取り消し.md")), "Escape cancels rename without hiding the window or changing the file");
                Until(() => !Field<bool>(form, "scanning"));
                search.Text = "子フォルダ"; PressFormKey(form, Keys.F2);
                Check(((TextBox)list.EditingControl).SelectedText == "子フォルダ", "F2 selects the entire folder name");
                ((TextBox)list.EditingControl).Text = "子フォルダ変更"; PressEditorKey(list, Keys.Enter);
                Until(() => !Field<bool>(form, "scanning") && Convert.ToString(list.Rows[0].Cells[0].Value) == "子フォルダ変更");
                Check(File.Exists(Path.Combine(temp, "子フォルダ変更", "nested.md")), "folder rename preserves child files");
                Check(System.Linq.Enumerable.Any(Field<System.Collections.Generic.List<SearchEntry>>(form, "catalog"), x => x.Name == "nested.md" && x.Parent == Path.Combine(temp, "子フォルダ変更")), "recursive results refresh child paths after a folder rename");
                search.Text = "タスク変更"; PressFormKey(form, Keys.F2);
                ((TextBox)list.EditingControl).Text = "別名.md"; PressEditorKey(list, Keys.Enter);
                Until(() => !Field<bool>(form, "scanning") && list.Rows.Count == 0);
                Check(File.Exists(Path.Combine(temp, "別名.md")) && search.Text == "タスク変更", "rename keeps the search query when the new name no longer matches");
                search.Text = "タスク"; form.BringToFrontForSearch();
                Check(form.Visible && search.SelectionLength == search.TextLength, "recall shows window and selects search text");
                form.Close();
                Check(!form.Visible && !form.IsDisposed, "close hides resident window without disposing");
                signal.Set(); Until(() => form.Visible);
                Check(form.Visible, "second-instance event recalls resident window");
                // Dispose explicitly: Close intentionally only hides the resident window.
            }
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
            using (var empty = new MainForm(new AppSettings { Roots = new System.Collections.Generic.List<string> { Path.Combine(temp, "missing") } }, true, signal, null))
            {
                empty.Show(); Until(() => Field<bool>(empty, "hasScanned"));
                Check(Field<Label>(empty, "empty").Text.Contains("ありません"), "empty initial scan leaves loading state");
                Check(Field<Label>(empty, "summary").Text.Contains("読み取りエラー"), "missing root is visible in status");
            }
            string linkRoot = Path.Combine(temp, "icho-fixture");
            Directory.CreateDirectory(Path.Combine(linkRoot, "2026-900_資料フォルダ"));
            string linkedMarkdown = Path.Combine(linkRoot, "2026-004_専攻長_旧長谷川研後任人事検討.md");
            File.WriteAllText(linkedMarkdown, "---\nmaterials_folder: 2026-004_旧長谷川研後任人事検討\n---\n# 案件\n");
            File.WriteAllText(Path.Combine(linkRoot, "metadataなし.md"), "# 通常のメモ\n");
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
            using (var form = new MainForm(new AppSettings { Roots = new System.Collections.Generic.List<string> { linkRoot } }, true, signal, null))
            {
                string openedUrl = null;
                int openCount = 0;
                form.IchoLauncher = url => { openedUrl = url; openCount++; };
                form.Show();
                var list = Field<DataGridView>(form, "results");
                var search = Field<TextBox>(form, "search");
                Until(() => list.Rows.Count == 4 && !Field<bool>(form, "scanning"));
                Check(list.Columns.Count == 4 && !list.Columns.Contains("Icho"), "icho links are independent results without an extra column");
                search.Text = "2026-004";
                string pathPrefix = "/personal/u067239a_icho2_osaka-u_ac_jp/Documents/!学内業務/2026年度/";
                string suffix = "&viewid=3826c9b0-7af4-49f7-b110-779ec85ff3f8";
                string expectedUrl = "https://icho2-my.sharepoint.com/my?id=" + Uri.EscapeDataString(pathPrefix + "2026-004_旧長谷川研後任人事検討") + suffix;
                Check(list.Rows.Count == 2 && Convert.ToString(IchoRow(list).Cells["Kind"].Value) == "icho" && Convert.ToString(MarkdownRow(list, linkedMarkdown).Cells["Kind"].Value) == "Markdown",
                    "search finds both the original Markdown and its separate icho result");
                Check(Convert.ToString(IchoRow(list).Cells["Name"].Value) == Path.GetFileNameWithoutExtension(linkedMarkdown) && IchoRow(list).Cells["Name"].ToolTipText == expectedUrl,
                    "icho result displays the task name and its generated URL tooltip");
                Check(((SearchEntry)IchoRow(list).Tag).Identity != ((SearchEntry)MarkdownRow(list, linkedMarkdown).Tag).Identity && ((SearchEntry)IchoRow(list).Tag).TargetPath == expectedUrl,
                    "icho and Markdown results have distinct identities and link targets");
                list.CurrentCell = IchoRow(list).Cells[0];
                var searchKey = PressControlKey(search, Keys.Enter);
                Check(openCount == 1 && openedUrl == expectedUrl && searchKey.SuppressKeyPress, "Enter in search opens the selected icho result");
                var resultKey = PressControlKey(list, Keys.Enter);
                Check(openCount == 2 && openedUrl == expectedUrl && resultKey.SuppressKeyPress, "Enter in results opens the selected icho result");
                DoubleClickCurrent(list);
                Check(openCount == 3 && openedUrl == expectedUrl, "double-clicking the icho result opens its URL");
                RefreshContextMenu(list);
                MenuItem(list, "開く").PerformClick();
                Check(openCount == 4 && openedUrl == expectedUrl, "standard Open context action opens the icho result");
                Check(!MenuItem(list, "名前の変更").Enabled, "rename context action is disabled for generated icho results");
                PressFormKey(form, Keys.F2);
                Check(!list.IsCurrentCellInEditMode && File.Exists(linkedMarkdown), "F2 on an icho result does not rename the source Markdown");
                PressFormKey(form, Keys.F5);
                Until(() => !Field<bool>(form, "scanning"));
                Check(list.Rows.Count == 2 && ((SearchEntry)list.CurrentRow.Tag).IsIcho && Field<System.Collections.Generic.List<string>>(form, "warnings").Count == 0,
                    "unchanged rescan preserves the selected icho result without duplicate-path errors");
                list.CurrentCell = MarkdownRow(list, linkedMarkdown).Cells[0];
                RefreshContextMenu(list);
                Check(MenuItem(list, "名前の変更").Enabled, "source Markdown remains renameable");
                PressFormKey(form, Keys.F2);
                Check(list.IsCurrentCellInEditMode, "F2 still edits the original Markdown result");
                PressEditorKey(list, Keys.Escape);
                // Cancelling rename queues its refresh; start that work before waiting
                // so the subsequent file rewrite cannot overlap the old scan.
                Application.DoEvents();
                Until(() => !Field<bool>(form, "scanning"));
                list.CurrentCell = IchoRow(list).Cells[0];
                PressControlKey(search, Keys.Alt | Keys.Enter);
                Check(openCount == 5 && openedUrl == expectedUrl, "Alt+Enter remains available for the icho result");
                DateTime originalModified = File.GetLastWriteTime(linkedMarkdown);
                File.WriteAllText(linkedMarkdown, "---\nmaterials_folder: 2026-004_旧長谷川研後任人事検討/追加 資料\n---\n# 案件\n");
                File.SetLastWriteTime(linkedMarkdown, originalModified);
                string updatedUrl = "https://icho2-my.sharepoint.com/my?id=" + Uri.EscapeDataString(pathPrefix + "2026-004_旧長谷川研後任人事検討/追加 資料") + suffix;
                Until(() => !Field<bool>(form, "scanning") && list.CurrentRow != null && ((SearchEntry)list.CurrentRow.Tag).IsIcho && ((SearchEntry)list.CurrentRow.Tag).IchoUrl == updatedUrl);
                Check(((SearchEntry)list.CurrentRow.Tag).Modified == originalModified && list.CurrentRow.Cells["Name"].ToolTipText == updatedUrl && MarkdownRow(list, linkedMarkdown) != null,
                    "watcher updates the selected icho result with the same timestamp while retaining its Markdown result");
                PressControlKey(list, Keys.Enter);
                Check(openCount == 6 && openedUrl == updatedUrl, "opening after a metadata edit uses the refreshed URL");
                search.Text = "metadataなし";
                Check(list.Rows.Count == 1 && !((SearchEntry)list.CurrentRow.Tag).IsIcho, "Markdown without folder metadata has no generated icho result");
                RefreshContextMenu(list);
                Check(!MenuItem(list, "ichoで開く").Enabled && !MenuItem(list, "ichoのリンクをコピー").Enabled,
                    "icho context actions are disabled when no link is available");
                PressControlKey(search, Keys.Alt | Keys.Enter); PressControlKey(list, Keys.Alt | Keys.Enter);
                Check(openCount == 6, "icho shortcuts do nothing for an unlinked Markdown");
                search.Text = "資料フォルダ";
                Check(list.Rows.Count == 1 && ((SearchEntry)list.CurrentRow.Tag).IsDirectory && !((SearchEntry)list.CurrentRow.Tag).IsIcho,
                    "local directories keep their folder result type");
                search.Text = "2026-004";
                list.CurrentCell = IchoRow(list).Cells[0];
                File.WriteAllText(linkedMarkdown, "---\nmaterials_folder:\n---\n# 案件\n");
                Until(() => !Field<bool>(form, "scanning") && list.Rows.Count == 1 && list.CurrentRow != null && !((SearchEntry)list.CurrentRow.Tag).IsIcho);
                PressControlKey(list, Keys.Alt | Keys.Enter);
                Check(openCount == 6 && ((SearchEntry)list.CurrentRow.Tag).IchoUrl == null && ((SearchEntry)list.CurrentRow.Tag).FullPath == linkedMarkdown,
                    "removing folder metadata removes the icho result while preserving its source Markdown");
            }
            string workInput = Path.Combine(temp, "working-folder-fixture");
            string workRoot = Path.Combine(temp, "working-folder-destination");
            Directory.CreateDirectory(workInput); Directory.CreateDirectory(workRoot);
            string workMarkdown = Path.Combine(workInput, "2026-093_情シス教務_追加タイトル.md");
            string newMarkdown = Path.Combine(workInput, "2026-106_スコープ.md");
            File.WriteAllText(workMarkdown, "---\nmaterials_folder: 2026-093_情シス教務_実作業\n---\n# 案件\n");
            File.WriteAllText(newMarkdown, "---\nmaterials_folder:\nonedrive_folder:\n---\n# 新規案件\n");
            using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
            using (var form = new MainForm(new AppSettings { Roots = new System.Collections.Generic.List<string> { workInput, workRoot } }, true, signal, null))
            {
                string openedFolder = null;
                bool existedWhenOpened = false;
                int openCount = 0;
                form.WorkingFolderRoot = workRoot;
                form.WorkingFolderLauncher = path => { openedFolder = path; existedWhenOpened = Directory.Exists(path); openCount++; };
                form.Show();
                var list = Field<DataGridView>(form, "results");
                var search = Field<TextBox>(form, "search");
                Until(() => list.Rows.Count == 3 && !Field<bool>(form, "scanning"));
                // Context actions and rename are used on a visible window.
                // Show its controls before exercising the editor and empty-state lifecycle.
                form.BringToFrontForSearch();
                Until(() => !Field<bool>(form, "scanning"));
                search.Text = "2026-093";
                list.CurrentCell = MarkdownRow(list, workMarkdown).Cells[0];
                OpenAndCloseContextMenu(list);
                string expectedFolder = Path.Combine(workRoot, "2026-093_情シス教務_実作業");
                Check(MenuItem(list, "作業フォルダ").Enabled && Directory.GetFileSystemEntries(workRoot).Length == 0,
                    "working-folder context action is available without creating a folder during scan or menu opening");
                MenuItem(list, "作業フォルダ").PerformClick();
                Check(openCount == 1 && openedFolder == expectedFolder && existedWhenOpened,
                    "working-folder action creates the metadata folder before launching it");
                Until(() => !Field<bool>(form, "scanning") && System.Linq.Enumerable.Any(System.Linq.Enumerable.Cast<DataGridViewRow>(list.Rows), row => ((SearchEntry)row.Tag).IsDirectory && ((SearchEntry)row.Tag).FullPath == expectedFolder));
                Check(!Directory.Exists(Path.Combine(workRoot, Path.GetFileNameWithoutExtension(workMarkdown))),
                    "working-folder action avoids creating a duplicate using the longer Markdown filename");
                string sentinel = Path.Combine(expectedFolder, "keep.txt");
                File.WriteAllText(sentinel, "preserved");
                list.CurrentCell = MarkdownRow(list, workMarkdown).Cells[0];
                OpenAndCloseContextMenu(list); MenuItem(list, "作業フォルダ").PerformClick();
                Until(() => !Field<bool>(form, "scanning"));
                Check(openCount == 2 && openedFolder == expectedFolder && File.ReadAllText(sentinel) == "preserved" && Directory.GetDirectories(workRoot).Length == 1,
                    "repeated working-folder action reopens the existing directory and preserves its contents");
                list.CurrentCell = IchoRow(list).Cells[0];
                OpenAndCloseContextMenu(list); MenuItem(list, "作業フォルダ").PerformClick();
                Until(() => !Field<bool>(form, "scanning"));
                Check(openCount == 3 && openedFolder == expectedFolder && existedWhenOpened,
                    "icho result opens the same working folder as its source Markdown");
                list.CurrentCell = System.Linq.Enumerable.Single(System.Linq.Enumerable.Cast<DataGridViewRow>(list.Rows), row => ((SearchEntry)row.Tag).IsDirectory && ((SearchEntry)row.Tag).FullPath == expectedFolder).Cells[0];
                OpenAndCloseContextMenu(list); MenuItem(list, "作業フォルダ").PerformClick();
                Until(() => !Field<bool>(form, "scanning"));
                Check(openCount == 4 && openedFolder == expectedFolder && Directory.GetDirectories(expectedFolder).Length == 0,
                    "local working-folder result opens itself without creating a nested duplicate");
                search.Text = "2026-106";
                list.CurrentCell = MarkdownRow(list, newMarkdown).Cells[0];
                PressFormKey(form, Keys.F2); RefreshContextMenu(list);
                Check(!MenuItem(list, "作業フォルダ").Enabled, "working-folder action is disabled during rename");
                PressEditorKey(list, Keys.Escape); Application.DoEvents();
                Until(() => !Field<bool>(form, "scanning"));
                OpenAndCloseContextMenu(list); MenuItem(list, "作業フォルダ").PerformClick();
                string fallbackFolder = Path.Combine(workRoot, "2026-106_スコープ");
                Check(openCount == 5 && openedFolder == fallbackFolder && existedWhenOpened,
                    "Markdown without folder metadata creates and opens a folder using its filename stem");
                Until(() => !Field<bool>(form, "scanning"));
                search.Text = "zz-no-working-folder-match";
                OpenAndCloseContextMenu(list);
                Check(list.Rows.Count == 0 && !MenuItem(list, "作業フォルダ").Enabled,
                    "working-folder action is disabled without a selected result");
            }
            Console.WriteLine(assertions + " UI assertions passed."); return 0;
        }
        catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        finally { if (Directory.Exists(temp)) Directory.Delete(temp, true); }
    }
}
