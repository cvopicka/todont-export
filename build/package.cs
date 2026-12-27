// Packages the published programs into the downloads, for CI:
//
//   dotnet run build/package.cs -- <version> <publish-dir> <dist-dir>
//
// <publish-dir>/<rid>/ must hold exactly one file: the single-file program. Each download gets a
// folder "todont-export-<version>/" with the program, README.txt and LICENSE.txt.
// Windows and macOS: .zip; Linux: .tar.gz. The program keeps its "can run" permission (0755).
// File times come from SOURCE_DATE_EPOCH (the commit time), so rebuilding the same commit gives
// the same archive contents.
using System.Formats.Tar;
using System.IO.Compression;
using System.Text;

if (args.Length != 3)
{
    Console.Error.WriteLine("usage: dotnet run build/package.cs -- <version> <publish-dir> <dist-dir>");
    return 2;
}
string version = args[0], publishDir = args[1], distDir = args[2];
string[] rids = ["win-x64", "win-arm64", "osx-arm64", "osx-x64", "linux-x64", "linux-arm64"];

DateTimeOffset time = long.TryParse(Environment.GetEnvironmentVariable("SOURCE_DATE_EPOCH"), out long epoch)
    ? DateTimeOffset.FromUnixTimeSeconds(epoch)
    : DateTimeOffset.UtcNow;
string root = $"todont-export-{version}";
string readme = File.ReadAllText(Path.Combine("build", "README.txt")).Replace("{VERSION}", version).ReplaceLineEndings("\n");
string license = File.ReadAllText("LICENSE").ReplaceLineEndings("\n");

Directory.CreateDirectory(distDir);
foreach (string rid in rids)
{
    bool windows = rid.StartsWith("win", StringComparison.Ordinal);
    string exe = windows ? "todont-export.exe" : "todont-export";
    string dir = Path.Combine(publishDir, rid);
    string[] files = Directory.GetFiles(dir);
    if (files.Length != 1 || Path.GetFileName(files[0]) != exe)
    {
        Console.Error.WriteLine($"{dir} must contain only {exe}, but has: {string.Join(", ", files.Select(Path.GetFileName))}");
        return 1;
    }
    byte[] program = File.ReadAllBytes(files[0]);
    // Windows readers expect CRLF line ends in .txt files.
    byte[] readmeBytes = Encoding.UTF8.GetBytes(windows ? readme.ReplaceLineEndings("\r\n") : readme);
    byte[] licenseBytes = Encoding.UTF8.GetBytes(windows ? license.ReplaceLineEndings("\r\n") : license);

    string name;
    if (rid.StartsWith("linux", StringComparison.Ordinal))
    {
        name = $"todont-export-{version}-{rid}.tar.gz";
        using FileStream file = File.Create(Path.Combine(distDir, name));
        using var gzip = new GZipStream(file, CompressionLevel.SmallestSize);
        using var tar = new TarWriter(gzip, TarEntryFormat.Ustar);
        AddTar(tar, $"{root}/{exe}", program, executable: true, time);
        AddTar(tar, $"{root}/README.txt", readmeBytes, executable: false, time);
        AddTar(tar, $"{root}/LICENSE.txt", licenseBytes, executable: false, time);
    }
    else
    {
        name = $"todont-export-{version}-{rid}.zip";
        using FileStream file = File.Create(Path.Combine(distDir, name));
        using var zip = new ZipArchive(file, ZipArchiveMode.Create);
        AddZip(zip, $"{root}/{exe}", program, executable: !windows, time);
        AddZip(zip, $"{root}/README.txt", readmeBytes, executable: false, time);
        AddZip(zip, $"{root}/LICENSE.txt", licenseBytes, executable: false, time);
    }
    Console.WriteLine($"{name}: {new FileInfo(Path.Combine(distDir, name)).Length / 1024 / 1024} MB");
}
return 0;

static void AddZip(ZipArchive zip, string path, byte[] bytes, bool executable, DateTimeOffset time)
{
    ZipArchiveEntry entry = zip.CreateEntry(path, CompressionLevel.SmallestSize);
    entry.LastWriteTime = time < new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero) ? new DateTimeOffset(1980, 1, 1, 0, 0, 0, TimeSpan.Zero) : time;
    // Unix file type and permissions in the high 16 bits: regular file, 0755 or 0644.
    entry.ExternalAttributes = unchecked((int)((executable ? 0x81EDu : 0x81A4u) << 16));
    using Stream stream = entry.Open();
    stream.Write(bytes);
}

static void AddTar(TarWriter tar, string path, byte[] bytes, bool executable, DateTimeOffset time)
{
    var entry = new UstarTarEntry(TarEntryType.RegularFile, path)
    {
        DataStream = new MemoryStream(bytes),
        Mode = executable
            ? UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute
            : UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead,
        ModificationTime = time,
        Uid = 0,
        Gid = 0,
        UserName = "",
        GroupName = "",
    };
    tar.WriteEntry(entry);
}
