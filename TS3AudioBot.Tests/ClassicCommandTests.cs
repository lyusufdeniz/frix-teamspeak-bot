using System.IO;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using TS3AudioBot.CommandSystem;
using TS3AudioBot.Config;
using TS3AudioBot.Dependency;
using TS3AudioBot.Frix;
using TS3AudioBot.ResourceFactories;
using TS3AudioBot.Rights;
using TSLib;

namespace TS3AudioBot.Tests;

public class ClassicCommandTests
{
	[Theory]
	[InlineData("play", true, 1)]
	[InlineData("play", false, 2)]
	[InlineData("add", true, 1)]
	[InlineData("history play", true, 1)]
	[InlineData("random seed", true, 2)]
	[InlineData("stop", false, 2)]
	[InlineData("list show", true, 0)]
	[InlineData("history last", false, 0)]
	[InlineData("ara", true, 0)]
	public void CommandsAreClassified(string command, bool args, int kind) => Assert.Equal((FrixClassic.Kind)kind, FrixClassic.Classify(command, args));

	[Theory]
	[InlineData("{}", 9, true)]
	[InlineData("{\"classicAccess\":\"nobody\"}", 9, false)]
	[InlineData("{\"classicAccess\":\"groups\",\"classicGroups\":\"6, 9\"}", 9, true)]
	[InlineData("{\"classicAccess\":\"groups\",\"classicGroups\":\"6\"}", 9, false)]
	[InlineData("{\"classicAccess\":\"groups\"}", 9, false)]
	public void AccessFollowsThePanelSetting(string config, ulong group, bool allowed)
	{
		var music = new MusicPlugin();
		music.Load((JsonObject)JsonNode.Parse(config));
		Assert.Equal(allowed, music.AllowsClassic([(ServerGroupId)group]));
	}

	[Fact]
	public void LocalFilesStayInsideTheMusicFolder()
	{
		var root = Path.Combine(Path.GetTempPath(), "frix-music");
		Assert.Equal(Path.Combine(root, "a", "b.mp3"), MediaResolver.InsideFolder(root, Path.Combine("a", "b.mp3")));
		Assert.Equal(Path.Combine(root, "b.mp3"), MediaResolver.InsideFolder(root, Path.Combine(root, "b.mp3")));
		Assert.Null(MediaResolver.InsideFolder(root, Path.Combine("..", "frix-music-other", "b.mp3")));
		Assert.Null(MediaResolver.InsideFolder(root, Path.Combine(Path.GetTempPath(), "b.mp3")));
		if (System.OperatingSystem.IsWindows())
			Assert.Null(MediaResolver.InsideFolder(root, @"\\server\share\b.mp3"));
	}

	/// <summary>Varsayılan yetkilerle gerçek komut yolundan geçer: iç içe ve kısaltılmış yazımlar izni aşamamalı.</summary>
	[Theory]
	[InlineData("!volume 5")]
	[InlineData("!add http://localhost/a.mp3")]
	[InlineData("!xecute (!volume 5)")]
	[InlineData("!if a == a (!add http://localhost/a.mp3)")]
	[InlineData("!volu 5")]
	public async Task DeniedCommandsCannotBeReachedIndirectly(string command)
	{
		FrixDb.Initialize();
		const string bot = "classic-test";
		var host = new FrixPluginHost(new PluginContext
		{
			BotName = bot, Client = null, Full = null, PlayManager = null, Player = null, Playlist = null,
			RunOnBot = f => f(), BaseNickname = () => "", RefreshAvatar = () => Task.CompletedTask,
		});
		try
		{
			FrixPluginHost.Save(bot, "g_music", true, new JsonObject { ["music.classicAccess"] = "groups", ["music.classicGroups"] = "6" });
			var denied = FrixText.Get("cmd.classic.denied");
			Assert.Equal(denied, await Run(bot, command, 9));
			Assert.NotEqual(denied, await Run(bot, command, 6));
		}
		finally
		{
			FrixPluginHost.Remove(bot, host);
			FrixDb.Exec("DELETE FROM plugins WHERE bot=$b", ("$b", bot));
		}
	}

	private static async Task<string> Run(string bot, string command, ulong group)
	{
		var dir = Directory.CreateTempSubdirectory("frix-rights").FullName;
		try
		{
			var root = ConfigEnumerable.CreateRoot<ConfRoot>();
			root.Rights.Path.Value = Path.Combine(dir, "rights.toml");
			var info = Utils.GetExecInfo("ic3");
			info.TryGet<CommandManager>(out var commands);
			var rights = new RightsManager(root.Rights);
			rights.SetRightsList(commands.AllRights);
			rights.CreateConfigIfNotExists();
			var conf = root.CreateBot();
			conf.Name = bot;
			info.AddModule(new CallerInfo(false) { CommandComplexityMax = 100 });
			info.AddModule(new ClientCall((Uid)"user", command, serverGroups: [(ServerGroupId)group]));
			info.AddModule(rights);
			info.AddModule(conf);
			await CommandManager.Execute(info, command);
			return "";
		}
		catch (CommandException ex) { return ex.Message; }
		finally { Directory.Delete(dir, true); }
	}
}
