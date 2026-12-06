using commonItems;
using log4net;
using System;
using System.IO;
using System.Linq;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Fronter.Services;

// EU5 has no launcher. The game keeps its playsets in <game docs>/playsets.json
// and finds mods by absolute folder path.
internal static class PlaysetManager {
	private static readonly ILog logger = LogManager.GetLogger("Playset manager");

	// Recognized by converter name (*ToEU5) or target game (EU5GAME).
	public static bool TargetsEU5(string converterName, string targetGame) {
		return converterName.EndsWith("toeu5", StringComparison.OrdinalIgnoreCase) ||
			string.Equals(targetGame, "EU5GAME", StringComparison.Ordinal);
	}

	// Adds a playset holding only our mod to EU5's playsets.json and makes it the active one.
	// A playset of the same name is replaced with overwritePlayset, left alone without it.
	// DLC choices are copied from the playset that was active. A missing file is created;
	// an unreadable one is left untouched. Returns false (with the reason logged) if the
	// playset could not be registered.
	public static bool RegisterEU5Playset(string playsetsPath, string playsetName, string modFolder, bool overwritePlayset) {
		try {
			JsonObject? file = ReadPlaysets(playsetsPath);
			if (file is null) {
				logger.Notice("Adding mod/playset to the game failed. You need to do it yourself in the game's Mods & DLCs menu.");
				return false;
			}
			JsonArray playsets = file["playsets"]!.AsArray();

			if (playsets.Any(playset => IsPlaysetNamed(playset, playsetName))) {
				if (!overwritePlayset) {
					logger.Notice($"Playset {playsetName} already exists, select it in the game's Mods & DLCs menu and play. Have fun!  -- Paradox Game Converters Team");
					return true;
				}
				logger.Info($"Replacing previous playset {playsetName}.");
			}

			var newPlayset = new JsonObject {
				["name"] = playsetName,
				["isActive"] = true,
				["isAutomaticallySorted"] = true,
				["orderedListMods"] = new JsonArray {
					new JsonObject {
						["path"] = GetEu5ModPath(modFolder),
						["isEnabled"] = true,
					},
				},
			};

			JsonNode? dlc = FindActivePlaysetDlc(playsets);
			if (dlc is not null) {
				newPlayset["DLC"] = dlc.DeepClone();
			} else {
				logger.Debug("No active playset to take DLC choices from, the game will use its defaults.");
			}

			// Old playsets of the same name go, earlier duplicates included.
			// Every other playset is kept, only switched off.
			var keptPlaysets = new JsonArray();
			foreach (JsonNode? playset in playsets) {
				if (IsPlaysetNamed(playset, playsetName)) {
					continue;
				}
				if (playset is JsonObject playsetObject) {
					playsetObject.Remove("isActive");
				}
				keptPlaysets.Add(playset?.DeepClone());
			}
			keptPlaysets.Add(newPlayset);
			file["playsets"] = keptPlaysets;

			WritePlaysets(playsetsPath, file);
			logger.Notice($"Playset {playsetName} created and made active. Start the game and play. Have fun! -- Paradox Game Converters Team");
			return true;
		} catch (Exception e) {
			logger.Error(e);
			logger.Notice("Adding mod/playset to the game failed. Is the game still running? You need to do it yourself in the game's Mods & DLCs menu.");
			return false;
		}
	}

	// EU5 refers to mods by absolute path with forward slashes and a trailing slash.
	private static string GetEu5ModPath(string modFolder) {
		string path = modFolder.Replace('\\', '/');
		if (!path.EndsWith('/')) {
			path += '/';
		}
		return path;
	}

	private static bool IsPlaysetNamed(JsonNode? playset, string playsetName) {
		return playset is JsonObject playsetObject &&
			playsetObject.TryGetPropertyValue("name", out JsonNode? name) &&
			name is JsonValue nameValue &&
			nameValue.TryGetValue(out string? nameString) &&
			string.Equals(nameString, playsetName, StringComparison.Ordinal);
	}

	// The game writes isActive only on the playset it loads.
	private static bool IsActivePlayset(JsonNode? playset) {
		return playset is JsonObject playsetObject &&
			playsetObject.TryGetPropertyValue("isActive", out JsonNode? isActive) &&
			isActive is JsonValue isActiveValue &&
			isActiveValue.TryGetValue(out bool active) &&
			active;
	}

	// Whatever DLC the player had switched on stays on in our playset.
	private static JsonNode? FindActivePlaysetDlc(JsonArray playsets) {
		foreach (JsonNode? playset in playsets) {
			if (IsActivePlayset(playset) &&
				playset is JsonObject playsetObject &&
				playsetObject.TryGetPropertyValue("DLC", out JsonNode? dlc)) {
				return dlc;
			}
		}
		return null;
	}

	// Missing file: a fresh EU5 install that never opened its mod menu. Starts the file the way the game does.
	// Returns null for a file we can't read or don't understand, so the player's playsets are never overwritten by our guess.
	private static JsonObject? ReadPlaysets(string playsetsPath) {
		if (!File.Exists(playsetsPath)) {
			return new JsonObject {
				["file_version"] = "1.0.0",
				["playsets"] = new JsonArray(),
			};
		}

		try {
			JsonNode? parsed = JsonNode.Parse(File.ReadAllText(playsetsPath));
			if (parsed is JsonObject file &&
				file.TryGetPropertyValue("playsets", out JsonNode? playsets) &&
				playsets is JsonArray) {
				return file;
			}
		} catch (JsonException) {
			// Reported below.
		}

		logger.Error($"{playsetsPath} is not a playset list we understand, leaving it alone.");
		return null;
	}

	// Through a temporary file, so a failed write never leaves the game with half a playsets.json.
	private static void WritePlaysets(string playsetsPath, JsonObject playsets) {
		string temporaryPath = $"{playsetsPath}.tmp";
		using (var stream = new FileStream(temporaryPath, FileMode.Create, FileAccess.Write, FileShare.None)) {
			using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions {
				Indented = true,
				IndentCharacter = '\t', // Tabs, like the game, and no BOM.
				IndentSize = 1,
				NewLine = "\n", // The game writes line feeds on every platform.
				Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
			})) {
				playsets.WriteTo(writer);
			}
			stream.WriteByte((byte)'\n');
		}
		File.Move(temporaryPath, playsetsPath, overwrite: true);
	}
}