namespace Base.Interfaces;

public interface IDataBase
{
    string DbFile { get; }
    void Execute(string sql);
    string GetValue(string sql);
    IList<string> GetColumn(string sql);
    Dictionary<string, string> GetRow(string sql);
    IList<Dictionary<string, string>> GetRows(string sql);
}