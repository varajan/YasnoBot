using Base.DTOs.Schedule;
using Base.Extensions;
using Base.Interfaces;
using Microsoft.Data.Sqlite;
using MoreLinq;

namespace Base.Services;

public class SQLiteDataBase(ILogger logger) : IDataBase
{
    private static string DatabaseFileName => $"{AppDomain.CurrentDomain.BaseDirectory}/DB.db";
    private static string ConnectionString => $"Data Source={DatabaseFileName}; Cache=Shared";

    public string DbFile => DatabaseFileName;

    private static SqliteConnection _connection;
    private SqliteConnection Connection
    {
        get
        {
            if (_connection == null || !IsReady)
            {
                _connection = new SqliteConnection(ConnectionString);
                _connection.Open();

                var newVersion = 2;
                var currentVersion = GetValue("PRAGMA user_version;").ToInt();
                if (currentVersion != newVersion)
                {
                    var createTablesCommand = @$"
                        CREATE TABLE IF NOT EXISTS Users (ID Number PRIMARY KEY, NAME TEXT, Notify INTEGER, IsAdmin INTEGER);
                        CREATE TABLE IF NOT EXISTS History (DateTime TEXT PRIMARY KEY, Status INTEGER);
                        CREATE TABLE IF NOT EXISTS Data (Key TEXT PRIMARY KEY, Value TEXT);
                        CREATE TABLE IF NOT EXISTS Settings (Key TEXT PRIMARY KEY, Value TEXT);

                        PRAGMA user_version = {newVersion};";

                    if (currentVersion < newVersion - 1) DropAll();
                    if (currentVersion == newVersion - 1) Migrate();
                    Execute(createTablesCommand, _connection);
                }
            }

            void DropAll()
            {
                var tableNames = GetColumn("SELECT name FROM sqlite_master WHERE type = 'table' AND name NOT LIKE 'sqlite_%'");
                var dropTablesCommands = tableNames.Select(x => $"DROP TABLE {x};");
                dropTablesCommands.ForEach(Execute);
            }

            void Migrate()
            {
                // Implement migration logic here if needed

                var status = Status.PowerOn;
                var today = DateTime.Today;
                var dateTime = new DateTime(today.Year, 1, 1).ToString("yyyy-MM-dd HH:mm:ss");

                Execute(@$"
BEGIN TRANSACTION;
UPDATE Settings SET Key = '{Constants.IPs}' WHERE Key = 'IP';
INSERT INTO History (DateTime, Status) VALUES ('{dateTime}', {(int)status});
ALTER TABLE Users ADD COLUMN Name TEXT DEFAULT '';
ALTER TABLE Users ADD COLUMN IsAdmin INTEGER DEFAULT 0;
COMMIT;");
            }

            return _connection;
        }
    }

    private static bool IsReady => File.Exists(DatabaseFileName);

    public void Execute(string sql) => Execute(sql, Connection);

    private void Execute(string sql, SqliteConnection connection = null)
    {
        var cmd = new SqliteCommand(sql, connection ?? Connection);

        try
        {
            cmd.ExecuteNonQuery();
            logger.Log(sql);
        }
        catch (Exception e)
        {
            Log(e, sql);
        }
        finally
        {
            cmd.Dispose();
        }
    }

    public string GetValue(string sql)
    {
        string result = null;
        var cmd = new SqliteCommand(sql, Connection);

        try
        {
            result = (cmd.ExecuteScalar() ?? string.Empty).ToString();
        }
        catch (Exception e)
        {
            Log(e, sql);
        }
        finally
        {
            cmd.Dispose();
        }

        return result;
    }

    public IList<string> GetColumn(string sql)
    {
        var result = new List<string>();
        var cmd = new SqliteCommand(sql, Connection);

        try
        {
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                result.Add(reader[Columns(sql).First()].ToString());
            }
        }
        catch (Exception e)
        {
            Log(e, sql);
        }
        finally
        {
            cmd.Dispose();
        }

        return result;
    }

    public IList<Dictionary<string, string>> GetRows(string sql)
    {
        var result = new List<Dictionary<string, string>>();
        var cmd = new SqliteCommand(sql, Connection);

        try
        {
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                var values = Columns(sql).ToDictionary(column => column, column => reader[column].ToString());
                result.Add(values);
            }
        }
        catch (Exception e)
        {
            Log(e, sql);
        }
        finally
        {
            cmd.Dispose();
        }

        return result;
    }

    public Dictionary<string, string> GetRow(string sql)
    {
        var result = new Dictionary<string, string>();
        var cmd = new SqliteCommand(sql, Connection);

        try
        {
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                result = Columns(sql).ToDictionary(column => column, column => reader[column].ToString());
            }
        }
        catch (Exception e)
        {
            Log(e, sql);
        }
        finally
        {
            cmd.Dispose();
        }

        return result;
    }

    private List<string> Columns(string sql)
    {
        var columns = sql.Replace("DISTINCT", string.Empty).SubString("select", "from").Trim().Split(",").Trim().ToList();

        if (columns.Count == 1 && columns[0] == "*")
        {
            var table = sql.SubString("from").Trim().Split(' ').First();
            columns = [.. GetColumn($"SELECT name FROM pragma_table_info('{table}')")];
        }

        return columns;
    }

    private void Log(Exception ex, string sql)
    {
        Console.WriteLine($"{ex.Message}{Environment.NewLine}{sql}{Environment.NewLine}{ex.StackTrace}");
        logger.Log(sql);
        logger.Log(ex);
    }
}
