using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace EasyWall.Lidar;

/// <summary>A felhasználó gépén lévő, újraindítást túlélő profilok. Minden profil külön JSON,
/// a legutoljára sikeresen mentett név egy külön fájlba kerül. Íráskor ideiglenes fájl védi a régi adatot.</summary>
public sealed class LidarConfigStore
{
    public string DirectoryPath { get; }
    private string LastPath => Path.Combine(DirectoryPath, "last-saved.txt");

    public LidarConfigStore(string? directory = null) =>
        DirectoryPath = directory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EasyWall", "Lidar", "Configs");

    // A név felhasználói szöveg, ezért nem használjuk közvetlenül elérési útként.
    private string ProfilePath(string name) =>
        Path.Combine(DirectoryPath, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(name.Trim().ToUpperInvariant()))) + ".json");

    public IReadOnlyList<string> ListNames()
    {
        if (!Directory.Exists(DirectoryPath)) return [];
        var names = new List<string>();
        foreach (string file in Directory.EnumerateFiles(DirectoryPath, "*.json"))
        {
            try
            {
                var config = LidarConfig.FromJson(File.ReadAllText(file));
                if (!string.IsNullOrWhiteSpace(config.Name)) names.Add(config.Name);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or ArgumentException or NotSupportedException)
            { /* Egy hibás idegen fájl miatt a többi profil továbbra is használható. */ }
        }
        return names.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    public LidarConfig Load(string name) => LidarConfig.FromJson(File.ReadAllText(ProfilePath(name)));
    public LidarConfig? LoadLast()
    {
        if (!File.Exists(LastPath)) return null;
        return Load(File.ReadAllText(LastPath).Trim());
    }

    /// <summary>Azonos név esetén frissítés, új név esetén új profil; a régi nevű fájl megmarad.</summary>
    public void Save(LidarConfig config)
    {
        string name = config.Name.Trim();
        if (name.Length is < 1 or > 100 || name.Any(char.IsControl))
            throw new ArgumentException("A profil neve 1–100 karakter legyen.");
        config.Name = name;
        string json = config.ToJson();
        Directory.CreateDirectory(DirectoryPath);
        AtomicWrite(ProfilePath(name), json);
        AtomicWrite(LastPath, name);
    }

    private static void AtomicWrite(string path, string content)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, content);
            File.Move(temp, path, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
}
