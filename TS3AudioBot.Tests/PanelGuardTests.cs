using System;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using TS3AudioBot.Helper;
using TS3AudioBot.Web;

namespace TS3AudioBot.Tests;

public class PanelGuardTests
{
	private static readonly DateTime Now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
	private static LoginLimiter Limiter() => new(5, TimeSpan.FromMinutes(10));

	[Fact]
	public void ParallelAttemptsCannotExceedTheLimit()
	{
		var limiter = Limiter();
		var allowed = 0;
		Parallel.For(0, 200, _ => { if (limiter.TryBegin("a", Now) is null) Interlocked.Increment(ref allowed); });
		Assert.Equal(5, allowed);
		Assert.Null(limiter.TryBegin("b", Now));
		Assert.NotNull(limiter.TryBegin("a", Now.AddMinutes(9)));
		Assert.Null(limiter.TryBegin("a", Now.AddMinutes(10)));
	}

	[Fact]
	public void OwnLoginDoesNotClearEarlierFailures()
	{
		var limiter = Limiter();
		for (int i = 0; i < 4; i++) Assert.Null(limiter.TryBegin("a", Now));
		Assert.Null(limiter.TryBegin("a", Now));
		limiter.Succeeded("a");
		Assert.Null(limiter.TryBegin("a", Now));
		Assert.NotNull(limiter.TryBegin("a", Now));
	}

	[Fact]
	public void SuccessfulLoginsAreNeverLimited()
	{
		var limiter = Limiter();
		for (int i = 0; i < 50; i++) { Assert.Null(limiter.TryBegin("a", Now)); limiter.Succeeded("a"); }
	}

	[Theory]
	[InlineData("203.0.113.5", "9.9.9.9", "9.9.9.9", "203.0.113.5")] // doğrudan bağlanan başlık uyduramaz
	[InlineData("127.0.0.1", "", "", "127.0.0.1")]
	[InlineData("127.0.0.1", "198.51.100.7", "", "198.51.100.7")]
	[InlineData("::ffff:127.0.0.1", "", "198.51.100.7", "198.51.100.7")]
	[InlineData("127.0.0.1", "9.9.9.9, 198.51.100.7", "", "198.51.100.7")] // soldaki uydurma
	[InlineData("127.0.0.1", "9.9.9.9", "198.51.100.7", "127.0.0.1")] // çelişki
	[InlineData("127.0.0.1", "bozuk", "", "127.0.0.1")]
	public void VisitorAddress(string connection, string forwarded, string real, string expected)
		=> Assert.Equal(expected, PanelClient.Resolve(IPAddress.Parse(connection), forwarded, real).ToString());

	[Fact]
	public void Ipv6IsLimitedPerNetwork()
	{
		Assert.Equal(PanelClient.LimitKey(IPAddress.Parse("2001:db8:1:2::1")), PanelClient.LimitKey(IPAddress.Parse("2001:db8:1:2:ffff::9")));
		Assert.NotEqual(PanelClient.LimitKey(IPAddress.Parse("2001:db8:1:2::1")), PanelClient.LimitKey(IPAddress.Parse("2001:db8:1:3::1")));
	}

	[Fact]
	public async Task HugeCoverIsRejectedFromItsHeader()
	{
		// sadece PNG başlığı: 9000x9000; piksel verisi çözülmeye çalışılsaydı farklı hata verirdi
		using var img = new Image<L8>(1, 1);
		using var mem = new MemoryStream();
		img.SaveAsPng(mem);
		var bytes = mem.ToArray();
		System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), 9000);
		System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), 9000);
		System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(29), Crc(bytes.AsSpan(12, 17)));
		var ex = await Assert.ThrowsAsync<AudioBotException>(() => ImageUtil.ResizeImageSave(new MemoryStream(bytes), CancellationToken.None));
		Assert.Contains("too large", ex.Message);
	}

	private static uint Crc(ReadOnlySpan<byte> data)
	{
		var crc = uint.MaxValue;
		foreach (var b in data)
		{
			crc ^= b;
			for (int i = 0; i < 8; i++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
		}
		return ~crc;
	}

	[Fact]
	public async Task NormalCoversAndAnimationsStillWork()
	{
		using var img = new Image<Rgba32>(640, 480);
		for (int i = 0; i < 3; i++) img.Frames.AddFrame(img.Frames.RootFrame);
		using var gif = new MemoryStream();
		img.SaveAsGif(gif);
		using var result = await ImageUtil.ResizeImageSave(new MemoryStream(gif.ToArray()), CancellationToken.None);
		using var back = Image.Load(result.Stream);
		Assert.Equal((320, 240, 4), (back.Width, back.Height, back.Frames.Count));
	}
}
