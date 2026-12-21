using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace AchievementLauncher;

public sealed class AppSettings
{
    public string Theme { get; set; } = "Auto";
    public int EffectsFps { get; set; } = 30;
    public string ParticleDensity { get; set; } = "High";
    public string ImageScaling { get; set; } = "HighQuality";
    public bool ShowAppId { get; set; }
    public bool CompactGamesList { get; set; } = true;
    public bool ShowAchievementDescriptions { get; set; }
    public bool ReduceMotion { get; set; }
    public bool ConfirmMassReset { get; set; } = true;
    public bool AutoSelectLastGame { get; set; }
    public uint? LastOpenedAppId { get; set; }
    public bool EncryptLocalCache { get; set; } = true;
}

public sealed class GameEntry : INotifyPropertyChanged
{
    private bool _isInstalled;
    private bool _hasLicense = true;
    private string _licenseReason = string.Empty;

    public uint AppId { get; init; }
    public string Name { get; init; } = string.Empty;

    public bool IsInstalled
    {
        get => _isInstalled;
        set => SetField(ref _isInstalled, value);
    }

    public bool HasLicense
    {
        get => _hasLicense;
        set => SetField(ref _hasLicense, value);
    }

    public string LicenseReason
    {
        get => _licenseReason;
        set => SetField(ref _licenseReason, value);
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return;

        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}