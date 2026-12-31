using System.Linq;
using TS3AudioBot.Frix;
using TS3AudioBot.ResourceFactories;

namespace TS3AudioBot.Tests;

public class YtdlpArgumentTests
{
	[Theory]
	[InlineData("dQw4w9WgXcQ", true)]
	[InlineData("-_abcDEF123", true)]
	[InlineData(null, false)]
	[InlineData("", false)]
	[InlineData("dQw4w9WgXc", false)]
	[InlineData("dQw4w9WgXcQQ", false)]
	[InlineData("dQw4w9WgXcQ\n", false)]
	[InlineData("dQw4w9WgXcQ\" --version \"", false)]
	[InlineData("https://youtu.be/dQw4w9WgXcQ", false)]
	public void YoutubeIdIsValidatedStrictly(string id, bool valid) => Assert.Equal(valid, FrixChat.IsYoutubeId(id));

	[Fact]
	public void UserTextStaysOneArgumentAfterSeparator()
	{
		const string text = "x\" --version \"y";
		foreach (var args in new[]
		{
			AutoplayPlugin.RelatedArgs(text), YoutubeDlHelper.SearchArgs(text),
			YoutubeDlHelper.PlaylistArgs(text), YoutubeDlHelper.SingleVideoArgs(text),
		})
		{
			Assert.Equal("--", args[^2]);
			Assert.Contains(text, args[^1]);
			Assert.DoesNotContain(args[..^1], a => a.Contains(text));
		}
	}
}
