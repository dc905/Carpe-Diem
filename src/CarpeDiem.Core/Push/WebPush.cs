using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace CarpeDiem.Core.Push;

/// <summary>
/// The two pieces of standard Web Push, built on .NET's own cryptography (no packages):
/// payload encryption (RFC 8291, "aes128gcm") and VAPID sender identification (RFC 8292).
/// </summary>
public static class WebPush
{
    private const int RecordSize = 4096;

    /// <summary>Creates a new P-256 key pair for signing (VAPID). Returns (publicKey, privateKey) as base64url.</summary>
    public static (string PublicKey, string PrivateKey) CreateVapidKeys()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var parameters = key.ExportParameters(includePrivateParameters: true);
        return (Base64Url.Encode(RawPublicKey(parameters)), Base64Url.Encode(parameters.D!));
    }

    /// <summary>
    /// The <c>Authorization</c> header value for a push service: a short-lived ES256 JWT plus our public key.
    /// </summary>
    public static string VapidAuthorization(string endpoint, string subject, string publicKey, string privateKey, DateTime nowUtc)
    {
        var audience = new Uri(endpoint).GetLeftPart(UriPartial.Authority);
        var header = Base64Url.Encode(JsonSerializer.SerializeToUtf8Bytes(new { typ = "JWT", alg = "ES256" }));
        var claims = Base64Url.Encode(JsonSerializer.SerializeToUtf8Bytes(new
        {
            aud = audience,
            exp = new DateTimeOffset(nowUtc.AddHours(12)).ToUnixTimeSeconds(),
            sub = subject,
        }));

        var unsigned = $"{header}.{claims}";
        using var key = ImportSigningKey(publicKey, privateKey);
        // .NET signs ES256 in the IEEE P1363 (r || s) form that JWTs require.
        var signature = key.SignData(Encoding.ASCII.GetBytes(unsigned), HashAlgorithmName.SHA256);
        return $"vapid t={unsigned}.{Base64Url.Encode(signature)}, k={publicKey}";
    }

    /// <summary>
    /// Encrypts a payload for one subscription (RFC 8291). The result is the request body, sent with
    /// <c>Content-Encoding: aes128gcm</c>.
    /// </summary>
    /// <param name="payload">The message (at most ~3.9 KB).</param>
    /// <param name="p256dh">The subscription's public key (base64url, 65 bytes uncompressed).</param>
    /// <param name="auth">The subscription's auth secret (base64url, 16 bytes).</param>
    /// <param name="serverKey">Optional fixed ephemeral key (tests only).</param>
    /// <param name="salt">Optional fixed salt (tests only).</param>
    public static byte[] Encrypt(byte[] payload, string p256dh, string auth, ECDiffieHellman? serverKey = null, byte[]? salt = null)
    {
        if (payload.Length > RecordSize - 16 - 1 - 86)
        {
            throw new ArgumentException("Push payloads must be under about 3.9 KB.", nameof(payload));
        }

        var userPublic = Base64Url.Decode(p256dh);
        var authSecret = Base64Url.Decode(auth);
        if (userPublic.Length != 65 || userPublic[0] != 0x04 || authSecret.Length < 16)
        {
            throw new ArgumentException("Invalid push subscription keys.");
        }

        using var ephemeral = serverKey is null ? ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256) : null;
        var local = serverKey ?? ephemeral!;
        var localPublic = RawPublicKey(local.ExportParameters(false));

        using var peer = ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = userPublic[1..33], Y = userPublic[33..65] },
        });
        var sharedSecret = local.DeriveRawSecretAgreement(peer.PublicKey);

        // IKM = HKDF(auth, ecdh_secret, "WebPush: info\0" || ua_public || as_public, 32)
        var keyInfo = Concat(Encoding.ASCII.GetBytes("WebPush: info\0"), userPublic, localPublic);
        var ikm = HKDF.DeriveKey(HashAlgorithmName.SHA256, sharedSecret, 32, authSecret, keyInfo);

        salt ??= RandomNumberGenerator.GetBytes(16);
        var contentKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 16, salt, Encoding.ASCII.GetBytes("Content-Encoding: aes128gcm\0"));
        var nonce = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 12, salt, Encoding.ASCII.GetBytes("Content-Encoding: nonce\0"));

        // A single record: the payload followed by the 0x02 "last record" delimiter.
        var plaintext = new byte[payload.Length + 1];
        payload.CopyTo(plaintext, 0);
        plaintext[^1] = 0x02;

        var ciphertext = new byte[plaintext.Length];
        var tag = new byte[16];
        using (var aes = new AesGcm(contentKey, 16))
        {
            aes.Encrypt(nonce, plaintext, ciphertext, tag);
        }

        // Header: salt (16) | record size (4, big-endian) | key id length (1) | key id (our public key)
        var header = new byte[16 + 4 + 1 + localPublic.Length];
        salt.CopyTo(header, 0);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(16, 4), RecordSize);
        header[20] = (byte)localPublic.Length;
        localPublic.CopyTo(header, 21);

        return Concat(header, ciphertext, tag);
    }

    /// <summary>Decrypts an aes128gcm push body (used by tests to check <see cref="Encrypt"/>).</summary>
    public static byte[] Decrypt(byte[] body, ECDiffieHellman userKey, byte[] authSecret)
    {
        var salt = body[..16];
        var idLength = body[20];
        var serverPublic = body[21..(21 + idLength)];
        var userPublic = RawPublicKey(userKey.ExportParameters(false));

        using var peer = ECDiffieHellman.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = serverPublic[1..33], Y = serverPublic[33..65] },
        });
        var sharedSecret = userKey.DeriveRawSecretAgreement(peer.PublicKey);
        var keyInfo = Concat(Encoding.ASCII.GetBytes("WebPush: info\0"), userPublic, serverPublic);
        var ikm = HKDF.DeriveKey(HashAlgorithmName.SHA256, sharedSecret, 32, authSecret, keyInfo);
        var contentKey = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 16, salt, Encoding.ASCII.GetBytes("Content-Encoding: aes128gcm\0"));
        var nonce = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 12, salt, Encoding.ASCII.GetBytes("Content-Encoding: nonce\0"));

        var encrypted = body[(21 + idLength)..];
        var plaintext = new byte[encrypted.Length - 16];
        using (var aes = new AesGcm(contentKey, 16))
        {
            aes.Decrypt(nonce, encrypted[..^16], encrypted[^16..], plaintext);
        }

        var end = Array.LastIndexOf(plaintext, (byte)0x02);
        return plaintext[..end];
    }

    public static byte[] RawPublicKey(ECParameters parameters) => Concat([0x04], parameters.Q.X!, parameters.Q.Y!);

    private static ECDsa ImportSigningKey(string publicKey, string privateKey)
    {
        var raw = Base64Url.Decode(publicKey);
        return ECDsa.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = raw[1..33], Y = raw[33..65] },
            D = Base64Url.Decode(privateKey),
        });
    }

    private static byte[] Concat(params byte[][] parts)
    {
        var result = new byte[parts.Sum(p => p.Length)];
        var offset = 0;
        foreach (var part in parts)
        {
            part.CopyTo(result, offset);
            offset += part.Length;
        }

        return result;
    }
}

/// <summary>What a notification shows. <see cref="Url"/> opens when it's tapped.</summary>
public sealed record PushMessage(string Title, string Body, string Url = "/", string? Tag = null);

public static class Base64Url
{
    public static string Encode(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    public static byte[] Decode(string text)
    {
        var s = text.Trim().Replace('-', '+').Replace('_', '/');
        return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
    }
}
