using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using TreasureChest.Source.Helpers.GOG.Responses;
using TreasureChest.Source.Services.Library;

namespace TreasureChest.Source.Services.GOG;

public enum ESessionState
{
    LoggedOut,
    Online,
    Offline
}

public enum TokenRefreshResult
{
    Success, 
    Unauthorized, 
    NetworkError
}

public class GogService
{
    // Consts:
    private const string ClientId = "46899977096215655";
    private const string ClientSecret = "9d85c43b1482497dbbce61f6e4aa173a433796eeae2ca8c5f6129f2dc4de46d9";
    private const string RedirectUri = "https://embed.gog.com/on_login_success?origin=client";
    
    // Private Members:
    private readonly HttpClient _httpClient;
    private readonly SemaphoreSlim _tokenRefreshLock = new(1, 1);
    private readonly ConcurrentDictionary<string, CacheEntry> _cache = [];
    
    private GogTokenResponse? _tokens;
    private DateTimeOffset _accessTokenExpiresAt = DateTimeOffset.MinValue;
    private GogUserDataResponse? _userData;

    private sealed record CacheEntry(object Data, DateTimeOffset ExpiresAt);

    private GogService()
    {
        _httpClient = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds(20)
        };
    }
    
    public async Task<bool> Login(string? authCode)
    {
        Secret.Module.Initialize();

        // If we did not get an authCode, then login modal either failed or was canceled.
        if (string.IsNullOrWhiteSpace(authCode))
            return false;
        
        // Fetching the tokens:
        var (tokens, _) = await RequestTokensAsync(new Dictionary<string, string>
        {
            ["client_id"] = ClientId,
            ["client_secret"] = ClientSecret,
            ["grant_type"] = "authorization_code",
            ["code"] = authCode,
            ["redirect_uri"] = RedirectUri
        });

        if (tokens is null || !tokens.IsValid)
            return false;
        
        SetTokens(tokens);

        if (!await RefreshUserInformationAsync())
            return false;

        await SaveRefreshTokenToKeyringAsync();
        
        return true;
    }
    
    public async Task<bool> RestoreSessionAsync()
    {
        if (string.IsNullOrEmpty(SettingsService.Instance.SavedUsername))
            return false;

        Secret.Module.Initialize();

        _userData ??= new GogUserDataResponse
        {
            Username = SettingsService.Instance.SavedUsername,
            UserId = SettingsService.Instance.SavedUserId,
            Email = SettingsService.Instance.SavedUserEmail
        };

        var refreshResult = await RefreshTokensAsync();

        switch (refreshResult)
        {
            case TokenRefreshResult.Unauthorized:
                ClearStoredSession();
                return false;
            case TokenRefreshResult.NetworkError:
                SessionState = ESessionState.Offline;
                await Console.Out.WriteLineAsync("[WARN] - Network unavailable. Restored session in Offline mode.");
                return true;
            case TokenRefreshResult.Success:
            default:
                if (!await RefreshUserInformationAsync())
                {
                    SessionState = ESessionState.Offline;
                }

                return true;
        }
    }

    private void ClearStoredSession()
    {
        _tokens = null;
        _userData = null;
        _cache.Clear();
        SessionState = ESessionState.LoggedOut;
        SettingsService.Instance.SavedUsername = string.Empty;
        SettingsService.Instance.SavedUserId = string.Empty;
        SettingsService.Instance.SavedUserEmail = string.Empty;
    }

    private async Task<(GogTokenResponse? Tokens, bool IsAuthRejected)> RequestTokensAsync(Dictionary<string, string> body)
    {
        try
        {
            using var response = await _httpClient.PostAsync("https://auth.gog.com/token", new FormUrlEncodedContent(body));

            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized)
                return (null, true);

            if (!response.IsSuccessStatusCode)
                return (null, false);
            
            await using var stream = await response.Content.ReadAsStreamAsync();
            var tokens = await JsonSerializer.DeserializeAsync<GogTokenResponse>(stream);
            return (tokens, false);
        }
        catch (Exception)
        {
            return (null, false);
        }
    }

    private async Task<TokenRefreshResult> RefreshTokensAsync()
    {
        await _tokenRefreshLock.WaitAsync();

        try
        {
            if (_tokens is not null && DateTimeOffset.UtcNow < _accessTokenExpiresAt)
                return TokenRefreshResult.Success;

            var userName = _userData?.Username ?? SettingsService.Instance.SavedUsername;
            var oldRefreshToken = _tokens?.RefreshToken ?? await SecretService.Instance.GetRefreshTokenAsync(userName);

            if (string.IsNullOrWhiteSpace(oldRefreshToken))
                return TokenRefreshResult.Unauthorized;

            var (tokens, isAuthRejected) = await RequestTokensAsync(new Dictionary<string, string>()
            {
                ["client_id"] = ClientId,
                ["client_secret"] = ClientSecret,
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = oldRefreshToken
            });

            if (isAuthRejected)
                return TokenRefreshResult.Unauthorized;

            if (tokens is null || !tokens.IsValid)
                return TokenRefreshResult.NetworkError;
            
            SetTokens(tokens);
            await SaveRefreshTokenToKeyringAsync();
            return TokenRefreshResult.Success;
        }
        finally
        {
            _tokenRefreshLock.Release();
        }
    }

    public async Task<bool> RefreshGameList()
    {
        await Console.Out.WriteLineAsync("[INFO] - Fetching the game list from GOG servers...");

        var gameResponse = await GetJsonAsync<GogOwnedGamesListResponse>("https://embed.gog.com/user/data/games");

        if (gameResponse?.Games is null)
        {
            await Console.Out.WriteLineAsync($"[ERROR] - Failed to fetch the game list.");
            return false;
        }
        
        await ProcessGameList(gameResponse);
        await Console.Out.WriteLineAsync($"[INFO] - Successfully retrieved the game list. Found {LibraryService.Instance.GamesCount} games.");
        
        return true;
    }

    public Task<GogResponseGameContent?> FetchGameContentDetails(GameEntry gameEntry, bool forceRefresh = false)
    {
        var cacheKey = $"content:{gameEntry.Id}";

        return GetOrFetchCachedAsync(
            cacheKey,
            TimeSpan.FromHours(12),
            forceRefresh,
            () => GetJsonAsync<GogResponseGameContent>($"https://embed.gog.com/account/gameDetails/{gameEntry.Id}.json")
        );
    }
    
    public Task<GogProductDescriptionResponse?> FetchGameDescription(GameEntry gameEntry, bool forceRefresh = false)
    {
        var cacheKey = $"desc:{gameEntry.Id}";

        return GetOrFetchCachedAsync(
            cacheKey,
            TimeSpan.FromDays(7),
            forceRefresh,
            () => GetJsonAsync<GogProductDescriptionResponse>($"https://api.gog.com/products/{gameEntry.Id}?expand=description")
        );
    }
    
    public Task<List<GogResponseGameDetails>?> FetchGameDlcContentDetails(GameEntry game, bool forceRefresh = false)
    {
        if (!game.HasDlc || string.IsNullOrWhiteSpace(game.GameLinks.AllProductsUrl))
            return Task.FromResult<List<GogResponseGameDetails>?>(null);

        return GetOrFetchCachedAsync(
            $"dlcs:{game.Id}",
            TimeSpan.FromHours(12),
            forceRefresh,
            () => GetJsonAsync<List<GogResponseGameDetails>>(game.GameLinks.AllProductsUrl)
        );
    }
    
    public async Task<string> ResolveFinalDownloadUrlAsync(string manualUrl)
    {
        var requestUrl = manualUrl.StartsWith('/')
            ? $"https://www.gog.com{manualUrl}"
            : manualUrl;

        using var response = await SendAuthorizedAsync(requestUrl, HttpCompletionOption.ResponseHeadersRead);

        if (response is null || (int)response.StatusCode is < 300 or > 399)
            return requestUrl;

        var redirectUri = response.Headers.Location;

        if (redirectUri is null)
            return requestUrl;

        return redirectUri.IsAbsoluteUri
            ? redirectUri.ToString()
            : $"https://www.gog.com{redirectUri}";
    }

    private async Task ProcessGameList(GogOwnedGamesListResponse gameList)
    {
        if (gameList.Games is null) return;

        var finalGameList = new List<GogResponseGameDetails>();
        var batches = gameList.Games.Chunk(50).ToList();
        var count = 1;

        foreach (var batch in batches)
        {
            await Console.Out.WriteLineAsync($"[INFO] - Fetching game details (Batch {count} of {batches.Count})...)");
            
            var idList = string.Join(",", batch);
            var url = $"https://embed.gog.com/products?ids={idList}&expand=description";
            
            var response = await _httpClient.GetAsync(url);

            if (!response.IsSuccessStatusCode)
            {
                var error = await response.Content.ReadAsStringAsync();
                await Console.Out.WriteLineAsync($"[ERROR] - GOG API returned {response.StatusCode}: {error}");
            }
            
            response.EnsureSuccessStatusCode();

            var fetchedDetails = await response.Content.ReadFromJsonAsync<List<GogResponseGameDetails>>();

            if (fetchedDetails is not null)
            {
                var onlyBaseGames = fetchedDetails
                    .Where(p => p.GameType is "game" or "pack").ToList();

                if (onlyBaseGames.Count > 0)
                {
                    finalGameList.AddRange(onlyBaseGames);
                }
            }
            
            count++;
        }
        
        // Do we have anything to sync?
        if (finalGameList.Count == 0) return;

        await LibraryService.Instance.CommitGamesAsync(finalGameList, true);
        await Console.Out.WriteAsync($"[INFO] - Commited a total of {finalGameList.Count} games to the LibraryService.");
    }

    private async Task<bool> RefreshUserInformationAsync()
    {
        _userData = await GetJsonAsync<GogUserDataResponse>("https://embed.gog.com/userData.json");

        if (_userData is null || !_userData.IsValid)
        {
            await Console.Out.WriteLineAsync("[ERROR] - Failed to fetch the user information.");
            return false;
        }
        
        // Saving into the configuration manager:
        SettingsService.Instance.SavedUsername = _userData.Username!;
        SettingsService.Instance.SavedUserId = _userData.UserId!;
        SettingsService.Instance.SavedUserEmail = _userData.Email!;
        SessionState = ESessionState.Online;
        
        return true;
    }

    private async Task SaveRefreshTokenToKeyringAsync()
    {
        var username = _userData?.Username;
        var refreshToken = _tokens?.RefreshToken;

        if (string.IsNullOrEmpty(username) || string.IsNullOrEmpty(refreshToken))
            return;
        
        try
        {
            await SecretService.Instance.SaveRefreshTokenAsync(username, refreshToken);
        }
        catch
        {
            // ignored
        }
    }

    private void SetTokens(GogTokenResponse tokens)
    {
        _tokens = tokens;
        var ttlSeconds = tokens.ExpiresIn > 120 ? tokens.ExpiresIn - 60 : 3000;
        _accessTokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(ttlSeconds);
    }

    private async Task<T?> GetJsonAsync<T>(string url)
    {
        using var response = await SendAuthorizedAsync(url, HttpCompletionOption.ResponseContentRead);

        if (response is null || !response.IsSuccessStatusCode)
            return default;
        
        await using var stream = await response.Content.ReadAsStreamAsync();
        return await JsonSerializer.DeserializeAsync<T>(stream);
    }

    private Task<HttpResponseMessage> SendOnceAsync(string url, HttpCompletionOption completionOption)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _tokens!.AccessToken);
        return _httpClient.SendAsync(request, completionOption);
    }

    private async Task<HttpResponseMessage?> SendAuthorizedAsync(string url, HttpCompletionOption completionOption)
    {
        if (_tokens is null || DateTimeOffset.UtcNow >= _accessTokenExpiresAt)
        {
            if (await RefreshTokensAsync() != TokenRefreshResult.Success)
                return null;
        }

        try
        {
            var response = await SendOnceAsync(url, completionOption);

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                response.Dispose();
                _accessTokenExpiresAt = DateTimeOffset.MinValue;

                if (await RefreshTokensAsync() != TokenRefreshResult.Success)
                    return null;

                response = await SendOnceAsync(url, completionOption);
            }

            SessionState = ESessionState.Online;
            return response;
        }
        catch (HttpRequestException)
        {
            if (IsLoggedIn)
            {
                SessionState = ESessionState.Offline;
            }

            return null;
        }
        catch (TaskCanceledException)
        {
            return null;
        }
    }

    private async Task<T?> GetOrFetchCachedAsync<T>(string key, TimeSpan ttl, bool forceRefresh, Func<Task<T?>> fetcher)
        where T : class
    {
        if (!forceRefresh && _cache.TryGetValue(key, out var entry) &&
            DateTimeOffset.UtcNow < entry.ExpiresAt && entry.Data is T typedValue)
        {
            return typedValue;
        }

        var fresh = await fetcher();

        if (fresh is not null)
        {
            _cache[key] = new CacheEntry(fresh, DateTimeOffset.UtcNow.Add(ttl));
        }

        return fresh;
    }
    
    // Properties:
    public static GogService Instance { get; } = new();
    public ESessionState SessionState { get; private set; } = ESessionState.LoggedOut;
    public bool IsLoggedIn => SessionState is ESessionState.Online or ESessionState.Offline;
    
    // The URL's used by the class:
    public static string UrlAuth => $"https://auth.gog.com/auth?client_id={ClientId}&redirect_uri={RedirectUri}&response_type=code&layout=client2";
}