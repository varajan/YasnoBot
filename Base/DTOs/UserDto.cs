namespace Base.DTOs;

public class UserDto
{
    public long Id { get; set; }
    public string Name { get; set; }
    public bool Notify { get; set; }
    public bool IsAdmin { get; set; }
}
