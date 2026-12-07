using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CarpeDiem.Core.Push;

namespace CarpeDiem.Core.Tests.Push;

public class WebPushTests
{
    [Fact]
    public void Encrypted_payload_decrypts_with_the_browsers_key()
    {
        using var browser = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var auth = RandomNumberGenerator.GetBytes(16);
        var p256dh = Base64Url.Encode(WebPush.RawPublicKey(browser.ExportParameters(false)));
        var message = Encoding.UTF8.GetBytes("{\"title\":\"Gym today 💪\"}");

        var body = WebPush.Encrypt(message, p256dh, Base64Url.Encode(auth));

        Assert.Equal(Convert.ToHexString(message), Convert.ToHexString(WebPush.Decrypt(body, browser, auth)));
        Assert.Equal(4096u, System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(body.AsSpan(16, 4)));
        Assert.Equal(65, body[20]);
    }

    [Fact]
    public void Each_message_uses_a_fresh_key_and_salt()
    {
        using var browser = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var p256dh = Base64Url.Encode(WebPush.RawPublicKey(browser.ExportParameters(false)));
        var auth = Base64Url.Encode(RandomNumberGenerator.GetBytes(16));

        var first = WebPush.Encrypt([1, 2, 3], p256dh, auth);
        var second = WebPush.Encrypt([1, 2, 3], p256dh, auth);

        Assert.NotEqual(Convert.ToHexString(first), Convert.ToHexString(second));
    }

    [Fact]
    public void Bad_subscription_keys_are_rejected()
    {
        Assert.Throws<ArgumentException>(() => WebPush.Encrypt([1], Base64Url.Encode(new byte[10]), Base64Url.Encode(new byte[16])));
    }

    [Fact]
    public void Vapid_header_carries_a_valid_es256_signature()
    {
        var (publicKey, privateKey) = WebPush.CreateVapidKeys();

        var header = WebPush.VapidAuthorization("https://web.push.apple.com/QGuQyavXutnMH", "mailto:me@example.com", publicKey, privateKey, new DateTime(2026, 12, 7, 12, 0, 0, DateTimeKind.Utc));

        var token = header["vapid t=".Length..header.IndexOf(',')];
        Assert.EndsWith($"k={publicKey}", header);
        var parts = token.Split('.');
        var claims = JsonDocument.Parse(Base64Url.Decode(parts[1])).RootElement;
        Assert.Equal("https://web.push.apple.com", claims.GetProperty("aud").GetString());
        Assert.Equal("mailto:me@example.com", claims.GetProperty("sub").GetString());

        var raw = Base64Url.Decode(publicKey);
        using var verifier = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = raw[1..33], Y = raw[33..] } });
        Assert.True(verifier.VerifyData(Encoding.ASCII.GetBytes($"{parts[0]}.{parts[1]}"), Base64Url.Decode(parts[2]), HashAlgorithmName.SHA256));
    }
}
