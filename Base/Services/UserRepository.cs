using Base.DTOs;
using Base.Interfaces;

namespace Base.Services;

public class UserRepository(IDataBase dataBase) : IUserRepository
{
    public bool Exists(long userId) =>
        dataBase.GetRows($"SELECT * FROM Users WHERE ID = {userId}").FirstOrDefault() != null;

    public UserDto? Get(long userId)
    {
        var user = dataBase.GetRows($"SELECT * FROM Users WHERE ID = {userId}").FirstOrDefault();

        return (user is null) ? null : GetUser(user);
    }

    public List<UserDto> GetAll() =>
        dataBase.GetRows("SELECT * FROM Users").Select(GetUser).ToList();

    public void Save(UserDto user)
    {
        dataBase.Execute($"INSERT OR REPLACE INTO Users (ID, Name, Notify, IsAdmin) VALUES ({user.Id}, '{user.Name}', {(user.Notify ? 1 : 0)}, {(user.IsAdmin ? 1 : 0)})");
    }

    private static UserDto GetUser(Dictionary<string, string> user) => new UserDto
    {
        Id = long.Parse(user["ID"]),
        Name = user["Name"],
        Notify = user["Notify"] == "1",
        IsAdmin = user["IsAdmin"] == "1"
    };
}
