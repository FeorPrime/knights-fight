using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace KnightFight.Bot;

public record BotSession(string Jwt, string OtpSeed);

public sealed class AuthClient(HttpClient client)
{
    public async Task RegisterAsync(string name, string secret, CancellationToken ct)
    {
        using var response = await PostEncryptedAsync("challenger", name, secret, null, ct);
        response.EnsureSuccessStatusCode();
    }

    public async Task<BotSession> LoginAsync(string name, string secret, CancellationToken ct)
    {
        using var clientKey = RSA.Create(2048);
        using var response = await PostEncryptedAsync("auth/login", name, secret, clientKey.ExportSubjectPublicKeyInfoPem(), ct);
        response.EnsureSuccessStatusCode();

        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        var result = document.RootElement.GetProperty("resultValue");
        var encryptedKey = Convert.FromBase64String(result.GetProperty("encryptedKey").GetString()!);
        var nonce = Convert.FromBase64String(result.GetProperty("nonce").GetString()!);
        var ciphertext = Convert.FromBase64String(result.GetProperty("ciphertext").GetString()!);
        var tag = Convert.FromBase64String(result.GetProperty("tag").GetString()!);
        var key = clientKey.Decrypt(encryptedKey, RSAEncryptionPadding.OaepSHA256);
        var plaintext = new byte[ciphertext.Length];
        try
        {
            if (key.Length != 32 || nonce.Length != 12 || tag.Length != 16)
                throw new CryptographicException("Invalid encrypted login response parameters.");
            using var aes = new AesGcm(key, 16);
            aes.Decrypt(nonce, ciphertext, tag, plaintext);
            var payload = Encoding.UTF8.GetString(plaintext);
            const string prefix = "JWT:";
            const string separator = "__OTP:";
            var separatorIndex = payload.IndexOf(separator, StringComparison.Ordinal);
            if (!payload.StartsWith(prefix, StringComparison.Ordinal) || separatorIndex <= prefix.Length ||
                separatorIndex + separator.Length >= payload.Length)
                throw new InvalidDataException("Invalid login response payload.");
            return new BotSession(payload[prefix.Length..separatorIndex], payload[(separatorIndex + separator.Length)..]);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }

    private async Task<HttpResponseMessage> PostEncryptedAsync(string path, string name, string secret, string? publicKey, CancellationToken ct)
    {
        using var keyResponse = await client.GetAsync("auth/public-key", ct);
        keyResponse.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await keyResponse.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        var pem = document.RootElement.GetProperty("result").GetString();
        if (string.IsNullOrEmpty(pem)) throw new InvalidDataException("Missing server public key.");

        using var serverKey = RSA.Create();
        serverKey.ImportFromPem(pem);
        var plaintext = JsonSerializer.SerializeToUtf8Bytes(new { ChallengerName = name, Secret = secret });
        try
        {
            var encrypted = serverKey.Encrypt(plaintext, RSAEncryptionPadding.OaepSHA256);
            using var content = JsonContent.Create(new
            {
                Algorithm = "RSA-OAEP-SHA256",
                Version = "1.0",
                Payload = Convert.ToBase64String(encrypted),
                OpenPayload = publicKey
            });
            return await client.PostAsync(path, content, ct);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plaintext);
        }
    }
}