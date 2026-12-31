using Microsoft.Data.Sqlite;
using SceneTrove.Kernel;
using SceneTrove.Modules.Search.Contracts;

namespace SceneTrove.Adapters.Models;

public sealed partial class SqliteVectorStore : ITextRecall
{
    // One private in-memory corpus per request. Never attach a catalog, reuse a grant,
    // or publish terms from another scope. Bound this optional lane separately.
    public IReadOnlyDictionary<string,double> Recall(string query, TextCandidate[] entries, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (entries.Length > 4096) throw new ReadFailure("over_budget");
        var result = new Dictionary<string,double>(StringComparer.Ordinal);
        if (entries.Length == 0 || string.IsNullOrWhiteSpace(query)) return result;
        string Clean(string text) => text.Normalize(System.Text.NormalizationForm.FormKC);
        var term = Clean(query.Trim());
        var fields = entries.Select(e => Clean(e.Fields)).ToArray();
        if (fields.Sum(t => (long)t.Length) > 4_194_304) throw new ReadFailure("over_budget");
        // FTS5 trigram MATCH cannot see one- and two-character substrings. Keep
        // literal short names as a tied lane. Do not assign a meaning to the term.
        if (term.EnumerateRunes().Take(3).Count() < 3)
        {
            for (int i=0; i<entries.Length; i++)
            {
                ct.ThrowIfCancellationRequested();
                if (fields[i].Contains(term, StringComparison.OrdinalIgnoreCase)) result.Add(entries[i].Id, 1d);
            }
            return result;
        }
        var phrases = term.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Where(s => s.EnumerateRunes().Take(3).Count() == 3).Distinct(StringComparer.OrdinalIgnoreCase);
        var match = string.Join(" OR ", phrases.Prepend(term).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(s => "\"" + s.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""));
        try
        {
            using var connection = new SqliteConnection("Data Source=:memory:;Pooling=False;Cache=Private");
            connection.Open();
            using var cancel = ct.Register(() => SQLitePCL.raw.sqlite3_interrupt(connection.Handle!));
            using var cmd = connection.CreateCommand();
            cmd.CommandText = "PRAGMA temp_store=MEMORY; CREATE VIRTUAL TABLE titles USING fts5(words,tokenize='trigram')";
            cmd.ExecuteNonQuery();
            using (var transaction = connection.BeginTransaction())
            {
                cmd.Transaction = transaction;
                cmd.CommandText = "INSERT INTO titles(rowid,words) VALUES ($id,$text)";
                var id = cmd.Parameters.Add("$id",SqliteType.Integer);
                var text = cmd.Parameters.Add("$text",SqliteType.Text);
                cmd.Prepare();
                for (int i=0; i<entries.Length; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    id.Value = i+1;
                    text.Value = fields[i];
                    cmd.ExecuteNonQuery();
                }
                transaction.Commit();
            }
            cmd.Transaction = null;
            cmd.Parameters.Clear();
            cmd.CommandText = "SELECT rowid,bm25(titles) FROM titles WHERE titles MATCH $query";
            cmd.Parameters.AddWithValue("$query", match);
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                ct.ThrowIfCancellationRequested();
                // FTS5 ranks better rows with smaller values. Only ordinal rank is used downstream.
                result.Add(entries[reader.GetInt32(0)-1].Id, -reader.GetDouble(1));
            }
            return result;
        }
        catch (SqliteException)
        {
            ct.ThrowIfCancellationRequested();
            throw new ReadFailure("text_unavailable");
        }
    }
}
