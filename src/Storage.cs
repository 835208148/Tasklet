using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

namespace QingDan
{
    public class Item
    {
        public string Id = Guid.NewGuid().ToString("N");
        public string Title, Notes = "", Due, Created, Finished, Day;
        public bool Done;
        public Item Copy() { return (Item)MemberwiseClone(); }
        public void Toggle(DateTime now)
        {
            Done = !Done;
            Finished = Done ? Stamp(now) : null;
            Day = Done ? DateKey(now) : null;
        }
        public static string DateKey(DateTime d) { return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
        public static string Stamp(DateTime d) { return d.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture); }
        public DateTime? Deadline()
        {
            DateTime value;
            return DateTime.TryParse(Due, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out value)
                ? value : (DateTime?)null;
        }
        public bool Overdue(DateTime now)
        {
            DateTime? value = Deadline();
            return !Done && value.HasValue && (Due.Length == 10 ? value.Value.Date < now.Date : value.Value <= now);
        }
    }

    public class Document
    {
        public int Version = 1;
        public List<Item> Items = new List<Item>();
        public bool Imported;
        public Document Copy()
        {
            return new Document { Imported = Imported, Items = Items.Select(t => t.Copy()).ToList() };
        }
        public IEnumerable<Item> Completed(string start, string end, string keyword)
        {
            string q = keyword.Trim();
            return Items.Where(t => t.Done && (start == null ||
                    (String.CompareOrdinal(t.Day, start) >= 0 && String.CompareOrdinal(t.Day, end) <= 0))
                && (t.Title.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    t.Notes.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0))
                .OrderByDescending(t => t.Day, StringComparer.Ordinal);
        }
        // Only exchange slots inside the displayed group. Hidden items keep their positions.
        public void Move(List<string> ids, string from, string to)
        {
            if (!ids.Contains(from) || !ids.Contains(to) || from == to) return;
            var group = Items.Where(t => ids.Contains(t.Id)).ToList();
            int target = group.FindIndex(t => t.Id == to);
            Item moving = group.Single(t => t.Id == from);
            group.Remove(moving);
            group.Insert(target, moving);
            int n = 0;
            for (int i = 0; i < Items.Count; i++)
                if (ids.Contains(Items[i].Id)) Items[i] = group[n++];
        }
    }

    public class Preferences
    {
        public bool Pinned = true;
        public double? Left, Top;
        public int LayoutVersion;
        public double Width, Height;
    }

    public class Storage
    {
        public readonly string Home;
        public string FileName { get; private set; }
        public Document Data { get; private set; }
        public string Notice;
        public bool Locked;
        static JavaScriptSerializer Json() { return new JavaScriptSerializer { MaxJsonLength = Int32.MaxValue }; }
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        public Storage(string home, string oldDirectory)
        {
            Home = home;
            Data = new Document();
            FileName = Path.Combine(home, "items.json");
            try
            {
                Directory.CreateDirectory(Home);
                string location = Path.Combine(Home, "location.txt");
                bool custom = File.Exists(location);
                if (custom) FileName = File.ReadAllText(location, Utf8).Trim();
                if (File.Exists(FileName)) Data = Read(FileName);
                else if (custom || File.Exists(FileName + ".bak"))
                    throw new IOException("找不到数据文件，请检查保存位置或恢复备份。");
                else if (oldDirectory != null)
                {
                    string path = LegacyPath(oldDirectory);
                    if (path != null)
                    {
                        Import(path);
                        Notice = "已从旧版复制 " + Data.Items.Count + " 条事项";
                    }
                }
            }
            catch (Exception ex)
            {
                Locked = true;
                Notice = "读取数据失败，请打开设置处理。";
                Problem = ex.Message;
            }
        }
        public string Problem;
        public static string LegacyPath(string dir)
        {
            string settings = Path.Combine(dir, "preferences.json");
            if (File.Exists(settings))
            {
                var config = Json().Deserialize<Dictionary<string, string>>(File.ReadAllText(settings));
                string file;
                if (config == null || !config.TryGetValue("database", out file) || String.IsNullOrWhiteSpace(file)
                    || !Path.IsPathRooted(file) || !File.Exists(file))
                    throw new IOException("旧版配置中的数据库不可用，请手动选择 tasks.sqlite3。");
                return file;
            }
            string local = Path.Combine(dir, "tasks.sqlite3");
            return File.Exists(local) ? local : null;
        }
        public static Document Read(string file)
        {
            string raw = File.ReadAllText(file, Utf8);
            var doc = Json().Deserialize<Document>(raw);
            if (doc == null || doc.Version != 1 || doc.Items == null || !raw.Contains("\"Items\"") ||
                doc.Items.Any(t => t == null || String.IsNullOrEmpty(t.Id) || String.IsNullOrWhiteSpace(t.Title)) ||
                doc.Items.Select(t => t.Id).Distinct().Count() != doc.Items.Count)
                throw new InvalidDataException("无法识别这份 Tasklet 数据，请选择有效备份。");
            foreach (var t in doc.Items) if (t.Notes == null) t.Notes = "";
            return doc;
        }
        static void Atomic(string path, string contents, bool backup, bool exclusive)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    byte[] bytes = Utf8.GetBytes(contents);
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }
                if (!exclusive && File.Exists(path)) File.Replace(temp, path, backup ? path + ".bak" : null);
                else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        public Preferences LoadPrefs()
        {
            try { return Json().Deserialize<Preferences>(File.ReadAllText(Path.Combine(Home, "window.json"))) ?? new Preferences(); }
            catch { return new Preferences(); }
        }
        public void SavePrefs(Preferences p) { Atomic(Path.Combine(Home, "window.json"), Json().Serialize(p), false, false); }
        public void Change(Action<Document> edit)
        {
            if (Locked) throw new IOException("请先在设置中恢复事项文件。");
            var next = Data.Copy();
            edit(next);
            Atomic(FileName, Json().Serialize(next), true, false);
            Data = next;
        }
        public void Import(string file)
        {
            if (Data.Imported) throw new InvalidOperationException("已经导入过旧版事项，不能重复导入。");
            var list = Legacy.Read(file);
            Change(doc => { doc.Items.AddRange(list); doc.Imported = true; });
        }
        public void Relocate(string dir)
        {
            string target = Path.Combine(dir, "items.json");
            if (Locked) throw new InvalidOperationException("请先恢复数据文件。");
            if (String.Equals(target, FileName, StringComparison.OrdinalIgnoreCase)) return;
            if (File.Exists(target) || File.Exists(target + ".bak")) throw new IOException("该目录已有 Tasklet 数据，请选择其他文件夹。");
            Atomic(target, Json().Serialize(Data), false, true);
            Read(target);
            Atomic(Path.Combine(Home, "location.txt"), target, false, false);
            FileName = target;
        }
        public void Recover(string path)
        {
            // Keep damaged data untouched, including when the selected source is a backup.
            var doc = new Document();
            if (path != null)
            {
                if (path.EndsWith(".sqlite3", StringComparison.OrdinalIgnoreCase))
                {
                    doc.Items = Legacy.Read(path);
                    doc.Imported = true;
                }
                else doc = Read(path);
            }
            string dir = Path.Combine(Home, "恢复-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
            Directory.CreateDirectory(dir);
            string target = Path.Combine(dir, "items.json");
            Atomic(target, Json().Serialize(doc), false, true);
            Atomic(Path.Combine(Home, "location.txt"), target, false, false);
            FileName = target;
            Data = doc;
            Locked = false;
            Notice = Problem = null;
        }
        static string Field(string s)
        {
            s = s ?? "";
            string trimmed = s.TrimStart();
            if ((trimmed.Length > 0 && "=+-@".Contains(trimmed[0])) ||
                (s.Length > 0 && "\t\r\n".Contains(s[0]))) s = "'" + s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }
        public static void Export(string file, IEnumerable<Item> rows)
        {
            if (!file.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) throw new IOException("请保存为 CSV 文件。");
            var result = new StringBuilder("\uFEFF事项,备注,截止时间,状态,完成日期,创建时间,完成时间\r\n");
            foreach (var t in rows)
            {
                var fields = new[] {t.Title, t.Notes, (t.Due ?? "").Replace('T',' '), t.Done ? "已完成" : "未完成",
                    t.Day, t.Created, t.Finished};
                result.AppendLine(String.Join(",", fields.Select(Field)));
            }
            Atomic(file, result.ToString(), false, false);
        }
    }

    // The old SQLite database is only opened for reading. All ordinary operations use managed code.
    static class Legacy
    {
        const string Dll = "winsqlite3.dll";
        [DllImport(Dll)] static extern int sqlite3_open_v2(byte[] path, out IntPtr db, int flags, IntPtr vfs);
        [DllImport(Dll)] static extern int sqlite3_close(IntPtr db);
        [DllImport(Dll)] static extern int sqlite3_prepare16_v2(IntPtr db, [MarshalAs(UnmanagedType.LPWStr)] string sql, int length, out IntPtr stmt, IntPtr tail);
        [DllImport(Dll)] static extern int sqlite3_step(IntPtr stmt);
        [DllImport(Dll)] static extern int sqlite3_column_count(IntPtr stmt);
        [DllImport(Dll)] static extern IntPtr sqlite3_column_name16(IntPtr stmt, int col);
        [DllImport(Dll)] static extern IntPtr sqlite3_column_text16(IntPtr stmt, int col);
        [DllImport(Dll)] static extern int sqlite3_finalize(IntPtr stmt);
        [DllImport(Dll)] static extern IntPtr sqlite3_errmsg16(IntPtr db);

        public static List<Item> Read(string file)
        {
            IntPtr db = IntPtr.Zero, stmt = IntPtr.Zero;
            try
            {
                if (sqlite3_open_v2(Encoding.UTF8.GetBytes(file + "\0"), out db, 1, IntPtr.Zero) != 0)
                    throw new IOException("无法只读打开旧版数据库。");
                if (sqlite3_prepare16_v2(db, "SELECT * FROM tasks", -1, out stmt, IntPtr.Zero) != 0)
                    throw new IOException(Marshal.PtrToStringUni(sqlite3_errmsg16(db)));
                var columns = new Dictionary<string,int>();
                for (int i=0; i<sqlite3_column_count(stmt); i++)
                    columns[Marshal.PtrToStringUni(sqlite3_column_name16(stmt,i))] = i;
                if (!columns.ContainsKey("title") || !columns.ContainsKey("done")) throw new IOException("旧版表结构不匹配。");
                Func<string,string> get = name => columns.ContainsKey(name)
                    ? Marshal.PtrToStringUni(sqlite3_column_text16(stmt, columns[name])) : null;
                var rows = new List<Tuple<long,long,Item>>();
                int step;
                while ((step = sqlite3_step(stmt)) == 100)
                {
                    long id, rank;
                    Int64.TryParse(get("id"), out id);
                    if (!Int64.TryParse(get("sort_order"), out rank)) rank = -id;
                    var t = new Item { Title = get("title"), Notes = get("note") ?? "", Due = get("deadline"),
                        Done = get("done") == "1", Day = get("completed_on"), Created = get("created_at"), Finished = get("completed_at") };
                    if (String.IsNullOrWhiteSpace(t.Title)) t.Title = "未命名事项";
                    rows.Add(Tuple.Create(rank, id, t));
                }
                if (step != 101) throw new IOException(Marshal.PtrToStringUni(sqlite3_errmsg16(db)));
                return rows.OrderBy(x => x.Item1).ThenByDescending(x => x.Item2).Select(x => x.Item3).ToList();
            }
            finally
            {
                if (stmt != IntPtr.Zero) sqlite3_finalize(stmt);
                if (db != IntPtr.Zero) sqlite3_close(db);
            }
        }
    }
}
