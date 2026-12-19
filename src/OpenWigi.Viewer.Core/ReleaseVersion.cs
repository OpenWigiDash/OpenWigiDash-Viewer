namespace OpenWigi.Viewer;

/// <summary>Versão de release (<c>1.2.3</c> ou <c>1.2.3-beta.1</c>), na ordem do SemVer.</summary>
public sealed record ReleaseVersion(int Major, int Minor, int Patch, string? Prerelease) : IComparable<ReleaseVersion>
{
    public bool IsPrerelease => Prerelease is not null;

    /// <summary>A versão deste app (a do assembly que chamou), ou null na build de desenvolvimento (0.0.0).</summary>
    public static ReleaseVersion? Of(System.Reflection.Assembly assembly)
    {
        var text = assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion;
        // O SDK junta "+<commit>" à versão.
        return TryParse(text?.Split('+')[0], out var version) && version is not { Major: 0, Minor: 0, Patch: 0 } ? version : null;
    }

    public static bool TryParse(string? text, out ReleaseVersion version)
    {
        version = null!;
        if (string.IsNullOrWhiteSpace(text))
            return false;
        text = text.Trim().TrimStart('v', 'V');
        var dash = text.IndexOf('-');
        var core = dash < 0 ? text : text[..dash];
        var pre = dash < 0 ? null : text[(dash + 1)..];
        var parts = core.Split('.');
        if (parts.Length != 3 || !int.TryParse(parts[0], out var major) || !int.TryParse(parts[1], out var minor)
            || !int.TryParse(parts[2], out var patch) || major < 0 || minor < 0 || patch < 0 || pre is { Length: 0 })
            return false;
        version = new ReleaseVersion(major, minor, patch, pre);
        return true;
    }

    public int CompareTo(ReleaseVersion? other)
    {
        if (other is null)
            return 1;
        var c = (Major, Minor, Patch).CompareTo((other.Major, other.Minor, other.Patch));
        if (c != 0)
            return c;
        // Sem sufixo vem depois do pré-release da mesma versão.
        if (Prerelease is null || other.Prerelease is null)
            return (Prerelease is null).CompareTo(other.Prerelease is null);
        var a = Prerelease.Split('.');
        var b = other.Prerelease.Split('.');
        for (var i = 0; i < Math.Min(a.Length, b.Length); i++)
        {
            var an = int.TryParse(a[i], out var x);
            var bn = int.TryParse(b[i], out var y);
            c = an && bn ? x.CompareTo(y) : an ? -1 : bn ? 1 : string.CompareOrdinal(a[i], b[i]);
            if (c != 0)
                return c;
        }
        return a.Length.CompareTo(b.Length);
    }

    public static bool operator >(ReleaseVersion a, ReleaseVersion b) => a.CompareTo(b) > 0;
    public static bool operator <(ReleaseVersion a, ReleaseVersion b) => a.CompareTo(b) < 0;
    public static bool operator >=(ReleaseVersion a, ReleaseVersion b) => a.CompareTo(b) >= 0;
    public static bool operator <=(ReleaseVersion a, ReleaseVersion b) => a.CompareTo(b) <= 0;

    public override string ToString() => Prerelease is null ? $"{Major}.{Minor}.{Patch}" : $"{Major}.{Minor}.{Patch}-{Prerelease}";
}
