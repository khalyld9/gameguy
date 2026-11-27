namespace GameGuy.Services;

/// <summary>
/// Manages the locally stored authentication key (saved in <see cref="SettingsService"/>).
/// API requests continue to pass this key via <see cref="GetValidAccessTokenAsync"/> as a Bearer token.
/// </summary>
public class AuthService(SettingsService settings)
{
    /// <summary>The locally stored authentication key, or null when not configured.</summary>
    public string? AuthKey => settings.AuthKey;

    /// <summary>True when a non-empty authentication key is configured.</summary>
    public bool HasKey => !string.IsNullOrWhiteSpace(settings.AuthKey);

    /// <summary>True when a non-empty authentication key is configured.</summary>
    public bool IsSignedIn => HasKey;

    /// <summary>True when no authentication key is configured.</summary>
    public bool IsGuest => !HasKey;

    public event Action? AuthStateChanged;

    /// <summary>Initializes auth state from local settings and notifies subscribers.</summary>
    public Task<bool> InitializeAsync()
    {
        AuthStateChanged?.Invoke();
        return Task.FromResult(HasKey);
    }

    /// <summary>Saves the provided authentication key locally and notifies subscribers.</summary>
    public void SetKey(string key)
    {
        string trimmed = key.Trim();
        if (string.IsNullOrEmpty(trimmed))
            throw new AuthException(Resources.Strings.Auth_Err_NotSignedIn);

        settings.AuthKey = trimmed;
        AuthStateChanged?.Invoke();
    }

    /// <summary>Clears the stored authentication key and notifies subscribers.</summary>
    public void ClearKey()
    {
        settings.AuthKey = null;
        AuthStateChanged?.Invoke();
    }

    public void SignOut() => ClearKey();

    /// <summary>Returns the stored authentication key for Bearer auth. Throws when no key is set.</summary>
    public Task<string> GetValidAccessTokenAsync()
    {
        string? key = settings.AuthKey;
        if (string.IsNullOrWhiteSpace(key))
            throw new AuthException(Resources.Strings.Auth_Err_NotSignedIn);

        return Task.FromResult(key);
    }
}

public class AuthException(string message) : Exception(message);
