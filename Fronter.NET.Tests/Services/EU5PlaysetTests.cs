using Fronter.Services;
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using Xunit;

namespace Fronter.Tests.Services;

public class EU5PlaysetTests {
	// EU5 1.4.9's playsets.json as the game writes it (from a real install, December 2026), trimmed to two playsets.
	// The player's playset is active and holds a workshop mod; the older one still has a display-name DLC entry the game left behind.
	private const string PlayersPlaysets = """
		{
			"file_version":	"1.0.0",
			"playsets":	[{
					"name":	"Initial playset",
					"isAutomaticallySorted":	true,
					"orderedListMods":	[],
					"DLC":	[{
							"paradoxAppId":	"Sacred Sites",
							"isEnabled":	true
						}]
				}, {
					"name":	"My usual mods",
					"isActive":	true,
					"isAutomaticallySorted":	false,
					"orderedListMods":	[{
							"path":	"C:/Program Files (x86)/Steam/steamapps/workshop/content/3450310/3605677866/",
							"isEnabled":	true
						}],
					"DLC":	[{
							"paradoxAppId":	"d000_shared",
							"isEnabled":	true
						}, {
							"paradoxAppId":	"d009_across_the_pillars",
							"isEnabled":	false
						}]
				}]
		}
		""";

	[Fact]
	public void EU5IsRecognizedByConverterNameOrTargetGame() {
		Assert.True(PlaysetManager.TargetsEU5("CK3ToEU5", "EU5GAME"));
		Assert.True(PlaysetManager.TargetsEU5("CK3toEU5", string.Empty));
		Assert.True(PlaysetManager.TargetsEU5("SomeOtherConverter", "EU5GAME"));

		Assert.False(PlaysetManager.TargetsEU5("EU5ToVic3", "VIC3GAME"));
		Assert.False(PlaysetManager.TargetsEU5("CK3ToEU4", "EU4GAME"));
	}

	[Fact]
	public void NewPlaysetHoldsOnlyOurModAndBecomesTheActiveOne() {
		using var scratch = new TempFolder("EU5PlaysetNew");
		string playsetsPath = scratch.Write("playsets.json", PlayersPlaysets);

		Assert.True(PlaysetManager.RegisterEU5Playset(playsetsPath, "CK3ToEU5: MyWorld", Eu5ModFolder(scratch), overwritePlayset: true));

		JsonNode file = ReadPlaysets(playsetsPath);
		var ours = Assert.IsType<JsonObject>(FindPlayset(file, "CK3ToEU5: MyWorld"));
		Assert.True(ours["isActive"]!.GetValue<bool>());
		Assert.True(ours["isAutomaticallySorted"]!.GetValue<bool>());
		JsonArray orderedListMods = ours["orderedListMods"]!.AsArray();
		JsonNode ourMod = Assert.Single(orderedListMods)!;
		Assert.Equal(ExpectedModPath(scratch), ourMod["path"]!.GetValue<string>());
		Assert.True(ourMod["isEnabled"]!.GetValue<bool>());
		Assert.Equal(1, CountActive(file));
	}

	[Fact]
	public void ModPathIsWrittenTheWayTheGameWritesIt() {
		// Forward slashes and a trailing slash, as in "C:/Users/.../Europa Universalis V/mod/test/".
		using var scratch = new TempFolder("EU5PlaysetPath");
		string playsetsPath = scratch.Write("playsets.json", PlayersPlaysets);

		Assert.True(PlaysetManager.RegisterEU5Playset(playsetsPath, "CK3ToEU5: MyWorld", Eu5ModFolder(scratch), overwritePlayset: true));

		var ours = Assert.IsType<JsonObject>(FindPlayset(ReadPlaysets(playsetsPath), "CK3ToEU5: MyWorld"));
		string path = ours["orderedListMods"]![0]!["path"]!.GetValue<string>();
		Assert.DoesNotContain('\\', path);
		Assert.EndsWith("/mod/MyWorld/", path, StringComparison.Ordinal);
	}

	[Fact]
	public void DLCChoicesAreTakenFromThePlayersActivePlayset() {
		using var scratch = new TempFolder("EU5PlaysetDLC");
		string playsetsPath = scratch.Write("playsets.json", PlayersPlaysets);

		Assert.True(PlaysetManager.RegisterEU5Playset(playsetsPath, "CK3ToEU5: MyWorld", Eu5ModFolder(scratch), overwritePlayset: true));

		JsonNode file = ReadPlaysets(playsetsPath);
		var playerPlayset = Assert.IsType<JsonObject>(FindPlayset(file, "My usual mods"));
		var ourPlayset = Assert.IsType<JsonObject>(FindPlayset(file, "CK3ToEU5: MyWorld"));
		Assert.True(JsonNode.DeepEquals(playerPlayset["DLC"], ourPlayset["DLC"]));
	}

	[Fact]
	public void PlayersOwnPlaysetsAreSwitchedOffButOtherwiseKept() {
		using var scratch = new TempFolder("EU5PlaysetKeep");
		string playsetsPath = scratch.Write("playsets.json", PlayersPlaysets);

		Assert.True(PlaysetManager.RegisterEU5Playset(playsetsPath, "CK3ToEU5: MyWorld", Eu5ModFolder(scratch), overwritePlayset: true));

		// Taking away isActive from the player's playset is the only change to it.
		JsonNode expected = JsonNode.Parse(PlayersPlaysets)!;
		expected["playsets"]!.AsArray()[1]!.AsObject().Remove("isActive");
		JsonNode file = ReadPlaysets(playsetsPath);
		JsonArray playsets = file["playsets"]!.AsArray();
		Assert.Equal(3, playsets.Count);
		Assert.True(JsonNode.DeepEquals(expected["playsets"]!.AsArray()[0], playsets[0]));
		Assert.True(JsonNode.DeepEquals(expected["playsets"]!.AsArray()[1], playsets[1]));
		Assert.Equal("1.0.0", file["file_version"]!.GetValue<string>());
	}

	[Fact]
	public void PreviousConversionsPlaysetIsReplacedWithOverwrite() {
		using var scratch = new TempFolder("EU5PlaysetReplace");
		string playsetsPath = scratch.Write("playsets.json", PlayersPlaysets);
		Assert.True(PlaysetManager.RegisterEU5Playset(playsetsPath, "CK3ToEU5: MyWorld", Eu5ModFolder(scratch), overwritePlayset: true));
		// The player meanwhile went back to their own mods.
		JsonNode file = ReadPlaysets(playsetsPath);
		JsonArray playsets = file["playsets"]!.AsArray();
		playsets[1]!.AsObject()["isActive"] = true;
		playsets[2]!.AsObject().Remove("isActive");
		scratch.Write("playsets.json", file.ToJsonString());

		Assert.True(PlaysetManager.RegisterEU5Playset(playsetsPath, "CK3ToEU5: MyWorld", Eu5ModFolder(scratch), overwritePlayset: true));

		file = ReadPlaysets(playsetsPath);
		Assert.Equal(1, CountPlaysets(file, "CK3ToEU5: MyWorld"));
		Assert.Equal(3, file["playsets"]!.AsArray().Count);
		Assert.True(Assert.IsType<JsonObject>(FindPlayset(file, "CK3ToEU5: MyWorld"))["isActive"]!.GetValue<bool>());
		Assert.Equal(1, CountActive(file));
	}

	[Fact]
	public void DuplicatePlaysetsOfOurNameAreAllCleanedUp() {
		// Two playsets named alike (made by hand in the game, say). Both go, one fresh playset remains.
		using var scratch = new TempFolder("EU5PlaysetDuplicates");
		JsonNode file = JsonNode.Parse(PlayersPlaysets)!;
		JsonArray playsets = file["playsets"]!.AsArray();
		playsets.Add(new JsonObject {
			["name"] = "CK3ToEU5: MyWorld",
			["orderedListMods"] = new JsonArray(),
		});
		playsets.Add(new JsonObject {
			["name"] = "CK3ToEU5: MyWorld",
			["orderedListMods"] = new JsonArray(),
		});
		string playsetsPath = scratch.Write("playsets.json", file.ToJsonString());

		Assert.True(PlaysetManager.RegisterEU5Playset(playsetsPath, "CK3ToEU5: MyWorld", Eu5ModFolder(scratch), overwritePlayset: true));

		file = ReadPlaysets(playsetsPath);
		Assert.Equal(1, CountPlaysets(file, "CK3ToEU5: MyWorld"));
		Assert.Single(Assert.IsType<JsonObject>(FindPlayset(file, "CK3ToEU5: MyWorld"))["orderedListMods"]!.AsArray());
	}

	[Fact]
	public void ExistingPlaysetIsLeftAloneWithoutOverwrite() {
		using var scratch = new TempFolder("EU5PlaysetNoOverwrite");
		JsonNode file = JsonNode.Parse(PlayersPlaysets)!;
		file["playsets"]!.AsArray().Add(new JsonObject {
			["name"] = "CK3ToEU5: MyWorld",
			["orderedListMods"] = new JsonArray(),
		});
		string playsetsPath = scratch.Write("playsets.json", file.ToJsonString());
		string before = File.ReadAllText(playsetsPath);

		Assert.True(PlaysetManager.RegisterEU5Playset(playsetsPath, "CK3ToEU5: MyWorld", Eu5ModFolder(scratch), overwritePlayset: false));

		Assert.Equal(before, File.ReadAllText(playsetsPath));
	}

	[Fact]
	public void OtherConversionsKeepTheirPlaysets() {
		using var scratch = new TempFolder("EU5PlaysetOtherConversion");
		string playsetsPath = scratch.Write("playsets.json", PlayersPlaysets);
		Assert.True(PlaysetManager.RegisterEU5Playset(playsetsPath, "CK3ToEU5: England", Eu5ModFolder(scratch, "England"), overwritePlayset: true));

		Assert.True(PlaysetManager.RegisterEU5Playset(playsetsPath, "CK3ToEU5: Byzantium", Eu5ModFolder(scratch, "Byzantium"), overwritePlayset: true));

		JsonNode file = ReadPlaysets(playsetsPath);
		var england = Assert.IsType<JsonObject>(FindPlayset(file, "CK3ToEU5: England"));
		Assert.Equal(ExpectedModPath(scratch, "England"), england["orderedListMods"]![0]!["path"]!.GetValue<string>());
		Assert.False(england.ContainsKey("isActive"));
		Assert.True(Assert.IsType<JsonObject>(FindPlayset(file, "CK3ToEU5: Byzantium"))["isActive"]!.GetValue<bool>());
	}

	[Fact]
	public void MissingPlaysetsFileIsCreated() {
		// A fresh install that never opened Mods & DLCs. With no playset to copy DLC choices from, the game decides.
		using var scratch = new TempFolder("EU5PlaysetNoFile");
		string playsetsPath = Path.Combine(scratch.Root, "playsets.json");

		Assert.True(PlaysetManager.RegisterEU5Playset(playsetsPath, "CK3ToEU5: MyWorld", Eu5ModFolder(scratch), overwritePlayset: true));

		JsonNode file = ReadPlaysets(playsetsPath);
		Assert.Equal("1.0.0", file["file_version"]!.GetValue<string>());
		JsonArray playsets = file["playsets"]!.AsArray();
		JsonNode ourPlayset = Assert.Single(playsets)!;
		Assert.True(ourPlayset["isActive"]!.GetValue<bool>());
		Assert.False(ourPlayset.AsObject().ContainsKey("DLC"));
	}

	[Fact]
	public void FileIsWrittenWithTabsAndWithoutBOMLikeTheGameDoes() {
		using var scratch = new TempFolder("EU5PlaysetFormat");
		string playsetsPath = scratch.Write("playsets.json", PlayersPlaysets);

		Assert.True(PlaysetManager.RegisterEU5Playset(playsetsPath, "CK3ToEU5: MyWorld", Eu5ModFolder(scratch), overwritePlayset: true));

		string content = Encoding.UTF8.GetString(File.ReadAllBytes(playsetsPath));
		Assert.StartsWith("{\n\t\"file_version\"", content, StringComparison.Ordinal);
		Assert.False(File.Exists($"{playsetsPath}.tmp"));
	}

	[Fact]
	public void UnreadableFileIsReportedAndLeftUntouched() {
		// Better no playset than the player's playsets thrown away.
		using var scratch = new TempFolder("EU5PlaysetBroken");
		const string halfAFile = "{ \"playsets\": [ half a file";
		const string notAList = "{ \"playsets\": \"not a list\" }";
		string broken = scratch.Write("playsets.json", halfAFile);
		string unexpected = scratch.Write("other/playsets.json", notAList);

		Assert.False(PlaysetManager.RegisterEU5Playset(broken, "CK3ToEU5: MyWorld", Eu5ModFolder(scratch), overwritePlayset: true));
		Assert.False(PlaysetManager.RegisterEU5Playset(unexpected, "CK3ToEU5: MyWorld", Eu5ModFolder(scratch), overwritePlayset: true));

		Assert.Equal(halfAFile, File.ReadAllText(broken));
		Assert.Equal(notAList, File.ReadAllText(unexpected));
	}

	private static string Eu5ModFolder(TempFolder scratch, string name = "MyWorld") {
		return Path.Combine(scratch.Root, "mod", name);
	}

	private static string ExpectedModPath(TempFolder scratch, string name = "MyWorld") {
		return Path.Combine(scratch.Root, "mod", name).Replace('\\', '/') + "/";
	}

	private static JsonNode ReadPlaysets(string path) {
		return JsonNode.Parse(File.ReadAllText(path))!;
	}

	private static JsonNode? FindPlayset(JsonNode file, string name) {
		return file["playsets"]!.AsArray().FirstOrDefault(playset => IsPlaysetNamed(playset, name));
	}

	private static bool IsPlaysetNamed(JsonNode? playset, string name) {
		return playset is JsonObject playsetObject &&
			playsetObject.TryGetPropertyValue("name", out JsonNode? nameNode) &&
			nameNode?.GetValue<string>() == name;
	}

	private static int CountPlaysets(JsonNode file, string name) {
		return file["playsets"]!.AsArray().Count(playset => IsPlaysetNamed(playset, name));
	}

	private static int CountActive(JsonNode file) {
		return file["playsets"]!.AsArray().Count(playset =>
			playset is JsonObject playsetObject &&
			playsetObject["isActive"]?.GetValue<bool>() == true);
	}

	private sealed class TempFolder : IDisposable {
		public TempFolder(string name) {
			Root = Path.Combine(Path.GetTempPath(), "Fronter.Tests", $"{name}-{Guid.NewGuid():N}");
			Directory.CreateDirectory(Root);
		}

		public string Root { get; }

		public string Write(string relativePath, string content) {
			string filePath = Path.Combine(Root, relativePath);
			string? directory = Path.GetDirectoryName(filePath);
			if (directory is not null) {
				Directory.CreateDirectory(directory);
			}
			File.WriteAllText(filePath, content);
			return filePath;
		}

		public void Dispose() {
			if (Directory.Exists(Root)) {
				Directory.Delete(Root, recursive: true);
			}
		}
	}
}