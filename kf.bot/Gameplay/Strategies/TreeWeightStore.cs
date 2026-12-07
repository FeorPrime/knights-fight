using Microsoft.Data.Sqlite;

namespace KnightFight.Bot;

internal readonly record struct TreeDecision(string Node, int Action);
internal readonly record struct TreeWeight(long Samples, double TotalReward);

internal sealed class TreeWeightStore : IDisposable
{
    private readonly SqliteConnection _connection;

    public TreeWeightStore(string path)
    {
        _connection = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = path,
            Pooling = false,
            DefaultTimeout = 5
        }.ToString());
        try
        {
            _connection.Open();
            using var schema = _connection.CreateCommand();
            schema.CommandText = """
                CREATE TABLE IF NOT EXISTS tree_weights (
                    matchup TEXT NOT NULL, node TEXT NOT NULL, action INTEGER NOT NULL,
                    samples INTEGER NOT NULL, total_reward REAL NOT NULL,
                    PRIMARY KEY (matchup, node, action)
                );
                CREATE TABLE IF NOT EXISTS tree_matches (
                    match_id TEXT NOT NULL, bot TEXT NOT NULL,
                    PRIMARY KEY (match_id, bot)
                );
                """;
            schema.ExecuteNonQuery();
        }
        catch
        {
            _connection.Dispose();
            throw;
        }
    }

    public Dictionary<TreeDecision, TreeWeight> Load(string matchup)
    {
        using var query = _connection.CreateCommand();
        query.CommandText = "SELECT node, action, samples, total_reward FROM tree_weights WHERE matchup = $matchup";
        query.Parameters.AddWithValue("$matchup", matchup);
        using var rows = query.ExecuteReader();
        var weights = new Dictionary<TreeDecision, TreeWeight>();
        while (rows.Read())
            weights.Add(new TreeDecision(rows.GetString(0), rows.GetInt32(1)),
                new TreeWeight(rows.GetInt64(2), rows.GetDouble(3)));
        return weights;
    }

    public void Learn(string matchId, string bot, string matchup, IEnumerable<TreeDecision> trace, double reward)
    {
        using var transaction = _connection.BeginTransaction();
        using var match = _connection.CreateCommand();
        match.Transaction = transaction;
        match.CommandText = "INSERT OR IGNORE INTO tree_matches (match_id, bot) VALUES ($id, $bot)";
        match.Parameters.AddWithValue("$id", matchId);
        match.Parameters.AddWithValue("$bot", bot);
        if (match.ExecuteNonQuery() == 0) return;

        using var update = _connection.CreateCommand();
        update.Transaction = transaction;
        update.CommandText = """
            INSERT INTO tree_weights (matchup, node, action, samples, total_reward)
            VALUES ($matchup, $node, $action, 1, $reward)
            ON CONFLICT (matchup, node, action) DO UPDATE SET
                samples = samples + 1, total_reward = total_reward + excluded.total_reward
            """;
        update.Parameters.AddWithValue("$matchup", matchup);
        update.Parameters.AddWithValue("$reward", reward);
        var node = update.Parameters.Add("$node", SqliteType.Text);
        var action = update.Parameters.Add("$action", SqliteType.Integer);
        foreach (var decision in trace)
        {
            node.Value = decision.Node;
            action.Value = decision.Action;
            update.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    public void Dispose() => _connection.Dispose();
}
