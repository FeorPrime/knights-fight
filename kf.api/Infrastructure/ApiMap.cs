namespace KnightFight.Api.Infrastructure;

public static partial class ApiMap
{
    // public static readonly string BASE_URL = Environment.GetEnvironmentVariable("DOMAIN") ?? "http://localhost/";

    private const string API_ROOT = "api";
    
    public const string HEALTH = $"{API_ROOT}/health";

    public static class Auth
    {
        private const string RESOURCE_ROOT = $"{API_ROOT}/auth";
        public const string GET_PUBLIC_KEY = $"{RESOURCE_ROOT}/public-key";
        // Successful login returns encrypted credentials and the advertised UDP host.
        public const string LOGIN = $"{RESOURCE_ROOT}/login";

    }
    
    public static class Challenger
    {
        private const string RESOURCE_ROOT = $"{API_ROOT}/challenger";
        public const string CREATE = RESOURCE_ROOT;
        public const string GET_ALL = RESOURCE_ROOT;
        public const string STREAM = $"{RESOURCE_ROOT}/stream";
        public const string AVATAR = $"{RESOURCE_ROOT}/{{id}}/avatar";
        public const string GET_STATS = $"{RESOURCE_ROOT}/{{id:long}}/stats";
        public const string RATING = $"{RESOURCE_ROOT}/{{id:long}}/rating";
    }

    public static class Leaderboard
    {
        public const string GET_TOP = $"{API_ROOT}/leaderboard";
    }

    public static class Stats
    {
        public const string GET_EQUIPMENT = $"{API_ROOT}/stats/equipment";
    }

    public static class Match
    {
        public const string ROSTER_QUERY = "roster";
        public const string GET_ALL = $"{API_ROOT}/match";
        public const string COLLECTION_STREAM = $"{API_ROOT}/match/stream";
        public const string GET_BY_ID = $"{API_ROOT}/match/{{id}}";
        public const string STATE = $"{API_ROOT}/match/{{id}}/state";
        public const string STREAM = $"{API_ROOT}/match/{{id}}/stream";
        public const string HISTORY = $"{API_ROOT}/match/{{id}}/history";
    }

    public static class Duel
    {
        public const string COLLECTION = $"{API_ROOT}/duel";
        public const string JOIN = $"{COLLECTION}/{{id:guid}}/join";
        public const string WAIT = $"{COLLECTION}/{{id:guid}}/wait";
    }

    public static class Lobby
    {
        public const string JOIN = $"{API_ROOT}/lobby";
        public const string STATUS = $"{API_ROOT}/lobby/status";
    }

    public static class News
    {
        public const string GET_FEED = $"{API_ROOT}/news";
    }
}
