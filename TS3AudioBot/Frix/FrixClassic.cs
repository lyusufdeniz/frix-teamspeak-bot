// Frix: TS3AudioBot'un kendi oynatma komutları (!play, !add, !stop ...) için panelden ayarlanan izin.
// Denetim komut çalışırken yapılır; böylece "!xecute (!add ...)" gibi iç içe yazımlar da kapsanır.

using System;
using System.Collections.Generic;
using TS3AudioBot.CommandSystem;
using TS3AudioBot.Config;
using TS3AudioBot.Dependency;
using TS3AudioBot.Playlists;

namespace TS3AudioBot.Frix;

public static class FrixClassic
{
	internal enum Kind { None, Add, Control }

	public const string Names = "!play, !add, !next, !previous, !pause, !stop, !seek, !volume, !clear, !jump, !repeat, !random, !history play, !list play, !search play";

	private static readonly HashSet<string> Add = new(StringComparer.OrdinalIgnoreCase)
		{ "play", "add", "from", "history play", "list play", "list queue", "search play", "search add" };
	private static readonly HashSet<string> Control = new(StringComparer.OrdinalIgnoreCase)
		{ "next", "previous", "pause", "stop", "seek", "volume", "clear", "jump", "repeat", "random" };

	internal static Kind Classify(string command, bool hasArguments)
	{
		if (command == "play" && !hasArguments) return Kind.Control; // sadece devam ettirir
		if (Add.Contains(command)) return Kind.Add;
		var space = command.IndexOf(' ');
		return Control.Contains(space < 0 ? command : command[..space]) ? Kind.Control : Kind.None;
	}

	/// <summary>TeamSpeak'ten yazan kişi bu klasik komutu kullanamıyorsa hata verir.</summary>
	public static void Check(ExecutionInformation info, string command, bool hasArguments)
	{
		var kind = Classify(command, hasArguments);
		if (kind == Kind.None) return;
		if (info.TryGet<CallerInfo>(out var caller) && caller.SkipRightsChecks) return;
		if (!info.TryGet<ClientCall>(out var call) || !info.TryGet<ConfBot>(out var conf)) return;

		if (FrixPluginHost.Find<MusicPlugin>(conf.Name) is { } music && !music.AllowsClassic(call.ServerGroups))
			throw new CommandException(FrixText.Get("cmd.classic.denied"), CommandExceptionReason.MissingRights);

		if (FrixPluginHost.Enabled<DjModePlugin>(conf.Name) is not { } dj) return;
		var error = kind == Kind.Add && info.TryGet<PlaylistManager>(out var list) ? dj.CheckAdd(call, list) : dj.CheckControl(call);
		if (error != null) throw new CommandException(error, CommandExceptionReason.CommandError);
	}
}
