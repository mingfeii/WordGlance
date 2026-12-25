using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using Microsoft.VisualBasic.FileIO;

namespace WordGlance;

internal sealed record ImportResult(int Entries, int Forms, int Skipped, string Sha256);

internal static class LexiconImporter
{
    // Destination must be a new, staging file, so a cancelled or failed import never overwrites an existing dictionary.
    public static ImportResult ImportCsv(string source, string destination, IProgress<int>? progress = null, CancellationToken token = default)
    {
        if (File.Exists(destination)) throw new IOException("导入临时数据库已存在。");
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(destination))!);
        string sha;
        using (var file = File.OpenRead(source)) sha = Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant();
        token.ThrowIfCancellationRequested();
        try
        {
            using var parser = new TextFieldParser(source, Encoding.UTF8, true)
            {
                TextFieldType = FieldType.Delimited, HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = false
            };
            parser.SetDelimiters(",");
            var headers = parser.ReadFields() ?? throw new InvalidDataException("CSV 为空。");
            int Index(string name) => Array.FindIndex(headers, x => x.Trim().TrimStart('\uFEFF').Equals(name, StringComparison.OrdinalIgnoreCase));
            int wi = Index("word"), ti = Index("translation"), pi = Index("phonetic"), ei = Index("exchange");
            if (wi < 0 || ti < 0) throw new InvalidDataException("CSV 必须包含 word 和 translation 列。");
            using var db = new SqliteConnection(destination, true);
            db.Execute("PRAGMA journal_mode=DELETE; PRAGMA synchronous=OFF; PRAGMA user_version=1;" +
                "CREATE TABLE entries(word TEXT PRIMARY KEY, translation TEXT NOT NULL, phonetic TEXT NOT NULL) WITHOUT ROWID;" +
                "CREATE TABLE forms(form TEXT NOT NULL, base TEXT NOT NULL, PRIMARY KEY(form,base)) WITHOUT ROWID;" +
                "CREATE TABLE metadata(key TEXT PRIMARY KEY, value TEXT NOT NULL) WITHOUT ROWID; BEGIN IMMEDIATE;");
            using var entry = db.Prepare("INSERT OR IGNORE INTO entries VALUES(?1,?2,?3)");
            using var form = db.Prepare("INSERT OR IGNORE INTO forms VALUES(?1,?2)");
            int rows = 0, skipped = 0;
            while (!parser.EndOfData)
            {
                token.ThrowIfCancellationRequested();
                string[]? fields;
                try { fields = parser.ReadFields(); }
                catch (MalformedLineException) { skipped++; continue; }
                if (fields is null) break;
                rows++;
                string Field(int index) => index >= 0 && index < fields.Length ? fields[index] : "";
                string word = OfflineDictionary.Normalize(Field(wi));
                string translation = Field(ti).Replace("\\n", "\n").Replace("\\r", "").Trim();
                string phonetic = Field(pi).Trim();
                if (word.Length == 0 || word.Length > 160 || string.IsNullOrWhiteSpace(translation) || translation.Length > 12000)
                { skipped++; continue; }
                try { entry.Bind(1, word); entry.Bind(2, translation); entry.Bind(3, phonetic); entry.Step(); }
                finally { entry.Reset(); }

                foreach (string part in Field(ei).Split('/', StringSplitOptions.RemoveEmptyEntries))
                {
                    int colon = part.IndexOf(':');
                    if (colon != 1 || part.Length <= 2) continue;
                    char type = part[0];
                    if (type is not ('0' or 's' or 'p' or 'd' or 'i' or '3' or 'r' or 't')) continue;
                    foreach (string value in part[2..].Split(new[] { ',', '|' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string other = OfflineDictionary.Normalize(value);
                        if (other.Length == 0 || other.Length > 160 || other == word) continue;
                        string from = type == '0' ? word : other, to = type == '0' ? other : word;
                        try { form.Bind(1, from); form.Bind(2, to); form.Step(); }
                        finally { form.Reset(); }
                    }
                }
                if (rows % 5000 == 0) progress?.Report(rows);
            }
            token.ThrowIfCancellationRequested();
            db.Execute("COMMIT;");
            int entries, forms;
            using (var count = db.Prepare("SELECT count(*) FROM entries")) { count.Step(); entries = count.Int(0); }
            using (var count = db.Prepare("SELECT count(*) FROM forms")) { count.Step(); forms = count.Int(0); }
            if (entries == 0) throw new InvalidDataException("CSV 中无可导入释义。");
            using var meta = db.Prepare("INSERT INTO metadata VALUES(?1,?2)");
            foreach (var (key, value) in new[] {
                ("entry_count", entries.ToString(CultureInfo.InvariantCulture)), ("source_name", Path.GetFileName(source)),
                ("source_sha256", sha), ("imported_utc", DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture)) })
            {
                try { meta.Bind(1, key); meta.Bind(2, value); meta.Step(); }
                finally { meta.Reset(); }
            }
            progress?.Report(rows);
            return new(entries, forms, skipped, sha);
        }
        catch
        {
            try { File.Delete(destination); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            throw;
        }
    }
}
