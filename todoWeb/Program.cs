using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using MySqlConnector;

var builder = WebApplication.CreateBuilder(args);

// ---------- Конфигурация ----------
string connString = builder.Configuration.GetConnectionString("Default")!;
string jwtKey = builder.Configuration["Jwt:Key"]!;
string jwtIssuer = builder.Configuration["Jwt:Issuer"]!;
string jwtAudience = builder.Configuration["Jwt:Audience"]!;

// ---------- JWT ----------
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))
        };
    });
builder.Services.AddAuthorization();

var app = builder.Build();
app.UseAuthentication();
app.UseAuthorization();



// =========================================================
// AUTH
// =========================================================
app.MapPost("/api/auth/login", async (LoginRequest req) =>
{
    await using var conn = new MySqlConnection(connString);
    await conn.OpenAsync();

    var cmd = new MySqlCommand(
        "SELECT ID, username, passHash, passSalt, status FROM users WHERE username = @u",
        conn);
    cmd.Parameters.AddWithValue("@u", req.Username);

    await using var reader = await cmd.ExecuteReaderAsync();
    if (!await reader.ReadAsync())
        return Results.Unauthorized();

    int id = reader.GetInt32("ID");
    string hash = reader.GetString("passHash");
    string salt = reader.GetString("passSalt");
    string status = reader.GetString("status");
    await reader.CloseAsync();

    if (!Helpers.VerifyPassword(req.Password, hash, salt))
        return Results.Unauthorized();

    var claims = new[]
    {
        new Claim(ClaimTypes.NameIdentifier, id.ToString()),
        new Claim(ClaimTypes.Name, req.Username),
        new Claim(ClaimTypes.Role, status)
    };

    var creds = new SigningCredentials(
        new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey)),
        SecurityAlgorithms.HmacSha256);

    var token = new JwtSecurityToken(
        issuer: jwtIssuer,
        audience: jwtAudience,
        claims: claims,
        expires: DateTime.UtcNow.AddHours(8),
        signingCredentials: creds);

    return Results.Ok(new
    {
        token = new JwtSecurityTokenHandler().WriteToken(token),
        status,
        userId = id
    });
});

// =========================================================
// NOTES (доступно всем авторизованным, но только свои)
// =========================================================
app.MapGet("/api/notes", async (ClaimsPrincipal user) =>
{
    int uid = Helpers.GetUserId(user);
    await using var conn = new MySqlConnection(connString);
    await conn.OpenAsync();

    var cmd = new MySqlCommand(
        "SELECT Id, Title, Content, IsDone, CreatedAt FROM notes WHERE UserId = @u ORDER BY Id DESC",
        conn);
    cmd.Parameters.AddWithValue("@u", uid);

    var list = new List<object>();
    await using var r = await cmd.ExecuteReaderAsync();
    while (await r.ReadAsync())
        list.Add(new
        {
            id = r.GetInt32("Id"),
            title = r.GetString("Title"),
            content = r.GetString("Content"),
            isDone = r.GetBoolean("IsDone"),
            createdAt = r.GetDateTime("CreatedAt")
        });

    return Results.Ok(list);
}).RequireAuthorization();

app.MapGet("/api/notes/{id:int}", async (int id, ClaimsPrincipal user) =>
{
    int uid = Helpers.GetUserId(user);
    await using var conn = new MySqlConnection(connString);
    await conn.OpenAsync();

    var cmd = new MySqlCommand(
        "SELECT Id, Title, Content, IsDone, CreatedAt FROM notes WHERE Id=@id AND UserId=@u",
        conn);
    cmd.Parameters.AddWithValue("@id", id);
    cmd.Parameters.AddWithValue("@u", uid);

    await using var r = await cmd.ExecuteReaderAsync();
    if (!await r.ReadAsync()) return Results.NotFound();

    return Results.Ok(new
    {
        id = r.GetInt32("Id"),
        title = r.GetString("Title"),
        content = r.GetString("Content"),
        isDone = r.GetBoolean("IsDone"),
        createdAt = r.GetDateTime("CreatedAt")
    });
}).RequireAuthorization();

app.MapPost("/api/notes", async (NoteCreateRequest req, ClaimsPrincipal user) =>
{
    int uid = Helpers.GetUserId(user);
    await using var conn = new MySqlConnection(connString);
    await conn.OpenAsync();

    var cmd = new MySqlCommand(
        "INSERT INTO notes (Title, Content, IsDone, UserId, CreatedAt) " +
        "VALUES (@t, @c, 0, @u, NOW()); SELECT LAST_INSERT_ID();",
        conn);
    cmd.Parameters.AddWithValue("@t", req.Title);
    cmd.Parameters.AddWithValue("@c", req.Content ?? "");
    cmd.Parameters.AddWithValue("@u", uid);

    int newId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
    return Results.Ok(new { id = newId });
}).RequireAuthorization();

app.MapPut("/api/notes/{id:int}", async (int id, NoteUpdateRequest req, ClaimsPrincipal user) =>
{
    int uid = Helpers.GetUserId(user);
    await using var conn = new MySqlConnection(connString);
    await conn.OpenAsync();

    var cmd = new MySqlCommand(
        "UPDATE notes SET Title=@t, Content=@c, IsDone=@d WHERE Id=@id AND UserId=@u",
        conn);
    cmd.Parameters.AddWithValue("@t", req.Title);
    cmd.Parameters.AddWithValue("@c", req.Content ?? "");
    cmd.Parameters.AddWithValue("@d", req.IsDone ?? false);
    cmd.Parameters.AddWithValue("@id", id);
    cmd.Parameters.AddWithValue("@u", uid);

    int rows = await cmd.ExecuteNonQueryAsync();
    return rows == 0 ? Results.NotFound() : Results.Ok();
}).RequireAuthorization();

app.MapDelete("/api/notes/{id:int}", async (int id, ClaimsPrincipal user) =>
{
    int uid = Helpers.GetUserId(user);
    await using var conn = new MySqlConnection(connString);
    await conn.OpenAsync();

    var cmd = new MySqlCommand(
        "DELETE FROM notes WHERE Id=@id AND UserId=@u", conn);
    cmd.Parameters.AddWithValue("@id", id);
    cmd.Parameters.AddWithValue("@u", uid);

    int rows = await cmd.ExecuteNonQueryAsync();
    return rows == 0 ? Results.NotFound() : Results.Ok();
}).RequireAuthorization();

// =========================================================
// USERS (только admin / superadmin)
// =========================================================
app.MapGet("/api/users", async (ClaimsPrincipal user) =>
{
    string status = Helpers.GetUserStatus(user);
    await using var conn = new MySqlConnection(connString);
    await conn.OpenAsync();

    string sql = status == "superadmin"
        ? "SELECT ID, username, status FROM users ORDER BY ID"
        : "SELECT ID, username, status FROM users WHERE status='user' ORDER BY ID";

    var cmd = new MySqlCommand(sql, conn);
    var list = new List<object>();
    await using var r = await cmd.ExecuteReaderAsync();
    while (await r.ReadAsync())
        list.Add(new
        {
            id = r.GetInt32("ID"),
            username = r.GetString("username"),
            status = r.GetString("status")
        });

    return Results.Ok(list);
}).RequireAuthorization(p => p.RequireRole("admin", "superadmin"));

app.MapGet("/api/users/{id:int}", async (int id, ClaimsPrincipal user) =>
{
    string status = Helpers.GetUserStatus(user);
    await using var conn = new MySqlConnection(connString);
    await conn.OpenAsync();

    var cmd = new MySqlCommand(
        "SELECT ID, username, status FROM users WHERE ID=@id", conn);
    cmd.Parameters.AddWithValue("@id", id);

    await using var r = await cmd.ExecuteReaderAsync();
    if (!await r.ReadAsync()) return Results.NotFound();

    string targetStatus = r.GetString("status");
    if (status != "superadmin" && targetStatus != "user")
        return Results.Forbid();

    return Results.Ok(new
    {
        id = r.GetInt32("ID"),
        username = r.GetString("username"),
        status = targetStatus
    });
}).RequireAuthorization(p => p.RequireRole("admin", "superadmin"));

app.MapPost("/api/users", async (UserCreateRequest req, ClaimsPrincipal user) =>
{
    string callerStatus = Helpers.GetUserStatus(user);

    string newStatus;
    if (callerStatus == "superadmin")
        newStatus = string.IsNullOrWhiteSpace(req.Status) ? "user" : req.Status!;
    else
        newStatus = "user"; // admin может создавать только юзеров

    if (string.IsNullOrWhiteSpace(req.Username) || string.IsNullOrWhiteSpace(req.Password))
        return Results.BadRequest("username and password are required");

    var (hash, salt) = Helpers.HashPassword(req.Password);

    await using var conn = new MySqlConnection(connString);
    await conn.OpenAsync();

    var cmd = new MySqlCommand(
        "INSERT INTO users (username, passHash, passSalt, status) " +
        "VALUES (@u, @h, @s, @st); SELECT LAST_INSERT_ID();",
        conn);
    cmd.Parameters.AddWithValue("@u", req.Username);
    cmd.Parameters.AddWithValue("@h", hash);
    cmd.Parameters.AddWithValue("@s", salt);
    cmd.Parameters.AddWithValue("@st", newStatus);

    try
    {
        int newId = Convert.ToInt32(await cmd.ExecuteScalarAsync());
        return Results.Ok(new { id = newId });
    }
    catch (MySqlException ex) when (ex.Number == 1062)
    {
        return Results.Conflict("username already exists");
    }
}).RequireAuthorization(p => p.RequireRole("admin", "superadmin"));

app.MapPut("/api/users/{id:int}", async (int id, UserUpdateRequest req, ClaimsPrincipal user) =>
{
    string callerStatus = Helpers.GetUserStatus(user);
    int callerId = Helpers.GetUserId(user);

    await using var conn = new MySqlConnection(connString);
    await conn.OpenAsync();

    // читаем текущего
    var read = new MySqlCommand(
        "SELECT username, passHash, passSalt, status FROM users WHERE ID=@id", conn);
    read.Parameters.AddWithValue("@id", id);

    string oldUsername, oldHash, oldSalt, oldStatus;
    await using (var r = await read.ExecuteReaderAsync())
    {
        if (!await r.ReadAsync()) return Results.NotFound();
        oldUsername = r.GetString("username");
        oldHash = r.GetString("passHash");
        oldSalt = r.GetString("passSalt");
        oldStatus = r.GetString("status");
    }

    // обычный админ может менять только юзеров
    if (callerStatus != "superadmin" && oldStatus != "user")
        return Results.Forbid();

    // пароль: если не передан или совпадает с текущим хэшем — не трогаем
    string newHash = oldHash, newSalt = oldSalt;
    if (!string.IsNullOrWhiteSpace(req.Password) && req.Password != oldHash)
        (newHash, newSalt) = Helpers.HashPassword(req.Password!);

    // статус: меняет только superadmin
    string newStatus = callerStatus == "superadmin"
        ? (string.IsNullOrWhiteSpace(req.Status) ? oldStatus : req.Status!)
        : oldStatus;

    string sql = callerStatus == "superadmin"
        ? "UPDATE users SET username=@u, passHash=@h, passSalt=@s, status=@st WHERE ID=@id"
        : "UPDATE users SET username=@u, passHash=@h, passSalt=@s WHERE ID=@id";

    var upd = new MySqlCommand(sql, conn);
    upd.Parameters.AddWithValue("@u", req.Username);
    upd.Parameters.AddWithValue("@h", newHash);
    upd.Parameters.AddWithValue("@s", newSalt);
    upd.Parameters.AddWithValue("@id", id);
    if (callerStatus == "superadmin")
        upd.Parameters.AddWithValue("@st", newStatus);

    await upd.ExecuteNonQueryAsync();
    return Results.Ok();
}).RequireAuthorization(p => p.RequireRole("admin", "superadmin"));

app.MapDelete("/api/users/{id:int}", async (int id, ClaimsPrincipal user) =>
{
    string callerStatus = Helpers.GetUserStatus(user);
    int callerId = Helpers.GetUserId(user);

    if (id == callerId)
        return Results.BadRequest("cannot delete yourself");

    await using var conn = new MySqlConnection(connString);
    await conn.OpenAsync();

    // смотрим статус удаляемого
    var read = new MySqlCommand("SELECT status FROM users WHERE ID=@id", conn);
    read.Parameters.AddWithValue("@id", id);

    string? targetStatus;
    await using (var r = await read.ExecuteReaderAsync())
    {
        if (!await r.ReadAsync()) return Results.NotFound();
        targetStatus = r.GetString("status");
    }

    if (callerStatus != "superadmin" && targetStatus != "user")
        return Results.Forbid();

    var del = new MySqlCommand("DELETE FROM users WHERE ID=@id", conn);
    del.Parameters.AddWithValue("@id", id);
    await del.ExecuteNonQueryAsync();

    return Results.Ok();
}).RequireAuthorization(p => p.RequireRole("admin", "superadmin"));

app.Run();
// ---------- DTO ----------
record LoginRequest(string Username, string Password);
record UserCreateRequest(string Username, string Password, string? Status);
record UserUpdateRequest(string Username, string? Password, string? Status);
record NoteCreateRequest(string Title, string? Content);
record NoteUpdateRequest(string Title, string? Content, bool? IsDone);

// ---------- Хэширование (совместимо с WPF) ----------

public static class Helpers
{
    public static (string Hash, string Salt) HashPassword(string plain)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(16);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(
            plain, salt, 600_000, HashAlgorithmName.SHA256, 32);
        return (Convert.ToBase64String(hash), Convert.ToBase64String(salt));
    }

    public static bool VerifyPassword(string plain, string savedHash, string savedSalt)
    {
        byte[] salt = Convert.FromBase64String(savedSalt);
        byte[] expected = Convert.FromBase64String(savedHash);
        byte[] actual = Rfc2898DeriveBytes.Pbkdf2(
            plain, salt, 600_000, HashAlgorithmName.SHA256, 32);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    public static int GetUserId(ClaimsPrincipal user) =>
        int.Parse(user.FindFirst(ClaimTypes.NameIdentifier)!.Value);

    public static string GetUserStatus(ClaimsPrincipal user) =>
        user.FindFirst(ClaimTypes.Role)!.Value;
}