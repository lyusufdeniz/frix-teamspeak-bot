// Frix web panel: giriş denemesi sınırı ve ters vekil (Caddy, nginx ...) arkasında gerçek adresin bulunması.

using Microsoft.AspNetCore.Http;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;

namespace TS3AudioBot.Web;

/// <summary>
/// Adres başına deneme sınırı. Deneme, şifre kontrolünden ÖNCE sayılır;
/// böylece aynı anda gönderilen istekler sınırı aşamaz.
/// </summary>
internal sealed class LoginLimiter(int maxFailures, TimeSpan lockout)
{
	private const int PruneAt = 5000;
	private readonly Dictionary<string, Entry> entries = [];
	private sealed class Entry { public int Count; public DateTime Until; }

	/// <summary>Bir deneme hakkı ayırır. Hak kalmadıysa beklenecek süreyi, varsa null döner.</summary>
	public TimeSpan? TryBegin(string key, DateTime now)
	{
		lock (entries)
		{
			if (entries.Count >= PruneAt)
				foreach (var old in entries.Where(e => e.Value.Until <= now).Select(e => e.Key).ToArray())
					entries.Remove(old);
			if (!entries.TryGetValue(key, out var e2) || e2.Until <= now)
				entries[key] = e2 = new Entry { Until = now + lockout };
			if (e2.Count >= maxFailures) return e2.Until - now;
			// süre, hakkın bittiği andan itibaren tam sayılır
			if (++e2.Count >= maxFailures) e2.Until = now + lockout;
			return null;
		}
	}

	/// <summary>
	/// Başarılı deneme kendi hakkını geri verir. Önceki hatalar silinmez; yoksa kendi hesabı olan biri
	/// araya giriş koyarak başkasının şifresini sınırsız deneyebilirdi.
	/// </summary>
	public void Succeeded(string key)
	{
		lock (entries)
			if (entries.TryGetValue(key, out var e) && --e.Count <= 0)
				entries.Remove(key);
	}
}

internal static class PanelClient
{
	private static readonly HashSet<IPAddress> Trusted = [];

	/// <summary>Bilgisayarın kendisi her zaman güvenilir vekildir; diğerleri ayardan gelir.</summary>
	public static void SetTrustedProxies(IEnumerable<string> addresses)
	{
		Trusted.Clear();
		foreach (var a in addresses)
			if (IPAddress.TryParse(a.Trim(), out var ip)) Trusted.Add(Normalize(ip));
	}

	public static IPAddress Normalize(IPAddress ip) => ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip;
	private static bool IsTrusted(IPAddress ip) => IPAddress.IsLoopback(ip) || Trusted.Contains(ip);

	public static bool ViaProxy(HttpContext ctx) => ctx.Connection.RemoteIpAddress is { } ip && IsTrusted(Normalize(ip));

	public static IPAddress? Address(HttpContext ctx) => ctx.Connection.RemoteIpAddress is { } ip
		? Resolve(ip, ctx.Request.Headers["X-Forwarded-For"].ToString(), ctx.Request.Headers["X-Real-IP"].ToString())
		: null;

	/// <summary>
	/// Başlıklara sadece bağlantı güvenilir bir vekilden geliyorsa bakılır. Listenin sağındaki ilk güvenilmeyen
	/// adres alınır (solundakileri istemci uydurabilir). İki başlık çelişiyorsa bağlantı adresi kullanılır.
	/// </summary>
	internal static IPAddress Resolve(IPAddress connection, string forwardedFor, string realIp)
	{
		connection = Normalize(connection);
		if (!IsTrusted(connection)) return connection;

		IPAddress? fromList = null;
		foreach (var part in forwardedFor.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Reverse())
		{
			if (!IPAddress.TryParse(part, out var ip)) return connection;
			fromList = Normalize(ip);
			if (!IsTrusted(fromList)) break;
		}
		var real = IPAddress.TryParse(realIp.Trim(), out var r) ? Normalize(r) : null;
		if (fromList != null && real != null && !fromList.Equals(real)) return connection;
		return fromList ?? real ?? connection;
	}

	/// <summary>Sınırlamada kullanılan anahtar. IPv6'da bir kişiye genelde bütün bir /64 verilir.</summary>
	internal static string LimitKey(IPAddress? ip)
	{
		if (ip is null) return "?";
		if (ip.AddressFamily != AddressFamily.InterNetworkV6 || IPAddress.IsLoopback(ip)) return ip.ToString();
		var bytes = ip.GetAddressBytes();
		Array.Clear(bytes, 8, 8);
		return new IPAddress(bytes) + "/64";
	}
}
