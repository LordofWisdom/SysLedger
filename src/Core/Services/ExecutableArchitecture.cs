using System.Buffers.Binary;

namespace ITDeviceReporting.Core.Services;

/// <summary>Reads from the header of a program file whether it is a 32-bit or a 64-bit program.</summary>
public static class ExecutableArchitecture
{
    private static readonly string[] InstallerNames = ["unins", "setup", "install", "msiexec", "vcredist", "vc_redist"];

    /// <summary>
    /// The program file in a DisplayIcon value such as <c>"C:\Program Files\App\app.exe",0</c>. Null for icons, network
    /// paths and installers: an installer is often 32-bit although the program is not.
    /// </summary>
    public static string? ProgramFileOf(string? displayIcon)
    {
        string path = (displayIcon ?? string.Empty).Trim();
        int comma = path.LastIndexOf(',');
        if (comma > 0 && int.TryParse(path.AsSpan(comma + 1), out _)) path = path[..comma];
        path = path.Trim().Trim('"');

        bool onDrive = path.Length > 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '\\';
        if (!onDrive || !path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return null;

        string file = path[(path.LastIndexOf('\\') + 1)..];
        bool installer = InstallerNames.Any(part => file.Contains(part, StringComparison.OrdinalIgnoreCase));
        bool windows = path.Contains(@"\Windows\", StringComparison.OrdinalIgnoreCase) || path.Contains(@"\Package Cache\", StringComparison.OrdinalIgnoreCase);
        return installer || windows ? null : path;
    }

    /// <summary>"32-bit", "64-bit" or empty when the file does not say it.</summary>
    public static string Read(Stream file)
    {
        ArgumentNullException.ThrowIfNull(file);
        Span<byte> header = stackalloc byte[64];
        if (file.ReadAtLeast(header, header.Length, throwOnEndOfStream: false) < header.Length || header[0] != 'M' || header[1] != 'Z') return string.Empty;

        int offset = BinaryPrimitives.ReadInt32LittleEndian(header[60..]);
        if (offset < header.Length || offset > file.Length - 6) return string.Empty;
        file.Position = offset;
        Span<byte> start = stackalloc byte[6];
        file.ReadExactly(start);
        if (start[0] != 'P' || start[1] != 'E' || start[2] != 0 || start[3] != 0) return string.Empty;

        return BinaryPrimitives.ReadUInt16LittleEndian(start[4..]) switch
        {
            0x8664 or 0xAA64 => "64-bit",
            // x86 is also what a .NET program for any processor says, so it is no answer
            _ => string.Empty
        };
    }
}
