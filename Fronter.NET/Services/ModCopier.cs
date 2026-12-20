using commonItems;
using Fronter.Models.Configuration;
using Fronter.Models.Database;
using log4net;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Mod = Fronter.Models.Database.Mod;

namespace Fronter.Services;

internal sealed class ModCopier(Config config) {
	private readonly ILog logger = LogManager.GetLogger("Mod copier");

	public bool CopyMod() {
		logger.Notice("Mod Copying Started.");
		if (!TryGetOutputFolder(out string outputFolder)) {
			return false;
		}
		if (!TryGetTargetModsFolder(out string destModsFolder)) {
			return false;
		}
		string? targetModName = DetermineTargetModName();
		if (string.IsNullOrEmpty(targetModName)) {
			return false;
		}

		var modFolderPath = Path.Combine(outputFolder, targetModName);
		if (!Directory.Exists(modFolderPath)) {
			logger.Error($"Copy Failed - Could not find mod folder: {modFolderPath}");
			return false;
		}

		// For games using mods with .metadata folders we need to skip .mod file requirement.
		bool skipModFile = ShouldModFileBeSkipped(outputFolder, targetModName);

		var modFilePath = Path.Combine(outputFolder, $"{targetModName}.mod");
		if (!skipModFile && !File.Exists(modFilePath)) {
			logger.Error($"Copy Failed - Could not find mod: {modFilePath}");
			return false;
		}

		var destModFilePath = Path.Combine(destModsFolder, $"{targetModName}.mod");
		var destModFolderPath = Path.Combine(destModsFolder, targetModName);
		if (!TryDeletePreviousModFileAndFolder(skipModFile, destModFilePath, destModFolderPath)) {
			return false;
		}

		if (!TryCopyModFileAndFolder(skipModFile, modFilePath, modFolderPath, destModFilePath, destModFolderPath)) {
			return false;
		}

		SetUpPlayset(destModsFolder, targetModName, destModFolderPath);

		return true;
	}

	private bool TryGetOutputFolder(out string outputFolder) {
		var converterFolder = config.ConverterFolder;
		if (!Directory.Exists(converterFolder)) {
			logger.Error("Copy failed - where is the converter?");
			outputFolder = string.Empty;
			return false;
		}

		outputFolder = Path.Combine(converterFolder, "output");
		if (!Directory.Exists(outputFolder)) {
			logger.Error("Copy failed - where is the converter's output folder?");
			return false;
		}

		return true;
	}

	private bool TryGetTargetModsFolder(out string destModsFolder) {
		string? targetModsFolder = config.TargetGameModsPath;
		if (targetModsFolder is null) {
			logger.Error("Copy failed - Target Folder isn't loaded!");
			destModsFolder = string.Empty;
			return false;
		}
		if (!Directory.Exists(targetModsFolder)) {
			logger.Error("Copy failed - Target Folder does not exist!");
			destModsFolder = string.Empty;
			return false;
		}

		destModsFolder = targetModsFolder;
		return true;
	}

	internal string? DetermineTargetModName() {
		string? targetName = null;
		foreach (var option in config.Options) {
			var value = option.GetValue();
			if (option.Name.Equals("output_name") && !string.IsNullOrEmpty(value)) {
				targetName = value;
			}
		}
		var requiredFiles = config.RequiredFiles;
		if (string.IsNullOrEmpty(targetName)) {
			var saveGame = requiredFiles.FirstOrDefault(f => string.Equals(f?.Name, "SaveGame", StringComparison.Ordinal), defaultValue: null);
			if (saveGame is null) {
				logger.Error("Copy failed - SaveGame does not exist!");
				return null;
			}
			var saveGamePath = saveGame.Value;
			if (string.IsNullOrEmpty(saveGamePath)) {
				logger.Error("Copy Failed - save game path is empty, did we even convert anything?");
				return null;
			}
			if (!File.Exists(saveGamePath)) {
				logger.Error("Copy Failed - save game does not exist, did we even convert anything?");
				return null;
			}
			if (Directory.Exists(saveGamePath)) {
				logger.Error("Copy Failed - Save game is a directory...");
				return null;
			}
			saveGamePath = CommonFunctions.TrimPath(saveGamePath);
			saveGamePath = CommonFunctions.NormalizeStringPath(saveGamePath);
			var pos = saveGamePath.LastIndexOf('.');
			if (pos != -1) {
				saveGamePath = saveGamePath[..pos];
			}
			targetName = saveGamePath;
		}

		targetName = CommonFunctions.ReplaceCharacter(targetName, '-');
		targetName = CommonFunctions.ReplaceCharacter(targetName, ' ');
		targetName = CommonFunctions.NormalizeUTF8Path(targetName);

		return targetName;
	}

	private static bool ShouldModFileBeSkipped(string outputFolder, string targetModName) {
		var metadataPath = Path.Combine(outputFolder, $"{targetModName}/.metadata");
		return Directory.Exists(metadataPath);
	}

	private bool TryCopyModFileAndFolder(bool skipModFile, string modFilePath, string modFolderPath, string destModFilePath, string destModFolderPath) {
		try {
			logger.Info("Copying mod to target location...");
			if (!skipModFile) {
				if (!SystemUtils.TryCopyFile(modFilePath, destModFilePath)) {
					logger.Error($"Could not copy file: {modFilePath}\nto {destModFilePath}");
					return false;
				}
			}
			if (!SystemUtils.TryCopyFolder(modFolderPath, destModFolderPath)) {
				logger.Error($"Could not copy folder: {modFolderPath}\nto {destModFolderPath}");
				return false;
			}
		} catch (Exception e) {
			logger.Error("Error while copying mod to target location.", e);
			return false;
		}

		logger.Notice($"Mod successfully copied to: {destModFolderPath}");
		return true;
	}

	private bool TryDeletePreviousModFileAndFolder(bool skipModFile, string destModFilePath, string destModFolderPath) {
		if (!skipModFile && File.Exists(destModFilePath)) {
			logger.Info("Previous mod file found, deleting...");
			try {
				File.Delete(destModFilePath);
			} catch (Exception e) {
				logger.Error($"Could not delete file: {destModFilePath}", e);
				return false;
			}
		}

		if (!Directory.Exists(destModFolderPath)) {
			return true;
		}

		logger.Info("Previous mod directory found, deleting...");
		if (FileSystemHelper.TryDeleteFolder(destModFolderPath)) {
			return true;
		}

		logger.Error($"Could not delete directory: {destModFolderPath}");
		return false;
	}

	private void SetUpPlayset(string targetModsDirectory, string targetModName, string destModFolder) {
		var gameDocsDirectory = Directory.GetParent(targetModsDirectory)?.FullName;
		if (gameDocsDirectory is null) {
			logger.Warn($"Couldn't get parent directory of \"{targetModsDirectory}\".");
			return;
		}

		string playsetName = $"{config.Name}: {targetModName}";
		if (PlaysetManager.TargetsEU5(config.Name, config.TargetGame)) {
			logger.Notice("Enabling Playset, please hold.");
			PlaysetManager.RegisterEU5Playset(
				Path.Combine(gameDocsDirectory, "playsets.json"),
				playsetName,
				destModFolder,
				overwritePlayset: true);
			return;
		}

		try {
			using var dbContext = TargetDbManager.GetLauncherDbContext(config);
			if (dbContext is null) {
				logger.Debug("Launcher's database not found.");
				return;
			}

			var dateTimeOffset = new DateTimeOffset(DateTime.UtcNow);
			string unixTimeMilliSeconds = dateTimeOffset.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);

			using var transaction = dbContext.Database.BeginTransaction();

			DeactivateCurrentPlayset(dbContext);

			// Check if a playset with the same name already exists.
			// Project only the playset id, so the query doesn't reference columns
			// that may be missing from older launcher databases (e.g. coverImagePath).
			string? playsetId = dbContext.Playsets
				.Where(p => p.Name == playsetName)
				.Select(p => (string?)p.Id)
				.FirstOrDefault();
			if (playsetId is not null) {
				UpdateExistingPlayset(dbContext, playsetId, unixTimeMilliSeconds);
			} else {
				playsetId = CreateNewPlayset(dbContext, playsetName, unixTimeMilliSeconds).Id;
			}

			AddModsToPlayset(targetModName, destModFolder, gameDocsDirectory, dbContext, playsetId);

			transaction.Commit();
			logger.Notice("Successfully set up playset.");
		} catch (Exception e) {
			logger.Error(e);
		}
	}

	private void UpdateExistingPlayset(LauncherDbContext dbContext, string playsetId, string unixTimeMilliSeconds) {
		logger.Debug("Removing mods from existing playset...");
		dbContext.PlaysetsMods
			.Where(pm => pm.PlaysetId == playsetId)
			.ExecuteDelete();

		logger.Debug("Re-activating existing playset...");
		dbContext.Playsets
			.Where(p => p.Id == playsetId)
			.ExecuteUpdate(setters => setters
				.SetProperty(p => p.IsActive, true)
				.SetProperty(p => p.UpdatedOn, unixTimeMilliSeconds));

		logger.Notice("Updated existing playset.");
	}

	private Playset CreateNewPlayset(LauncherDbContext dbContext, string playsetName, string unixTimeMilliSeconds) {
		logger.Debug("Creating new playset...");
		var playset = new Playset {
			Id = Guid.NewGuid().ToString(),
			Name = playsetName,
			IsActive = true,
			IsRemoved = false,
			HasNotApprovedChanges = false,
			CreatedOn = unixTimeMilliSeconds,
		};
		dbContext.Playsets.Add(playset);
		dbContext.SaveChanges();

		return playset;
	}

	private void AddModsToPlayset(string targetModName, string destModFolder, string gameDocsDirectory, LauncherDbContext dbContext, string playsetId) {
		logger.Debug("Adding mods to playset...");

		var playsetInfo = LoadPlaysetInfo();
		if (playsetInfo.Count == 0) {
			var gameRegistryId = $"mod/{targetModName}.mod";
			var mod = AddModToDb(dbContext, targetModName, gameRegistryId, destModFolder);
			AddModToPlayset(dbContext, mod, playsetId);
		}
		foreach (var (playsetModName, playsetModPath) in playsetInfo) {
			string playsetModPathWithBackSlashes = playsetModPath.Replace('/', '\\');

			// Try to get an ID of existing matching mod.
			var mod = dbContext.Mods.FirstOrDefault(m => m.Name == playsetModName ||
													m.DirPath == playsetModPath ||
													m.DirPath == playsetModPathWithBackSlashes);
			if (mod is not null) {
				AddModToPlayset(dbContext, mod, playsetId);
			} else {
				var gameRegistryId = playsetModPath;
				if (!gameRegistryId.StartsWith("mod/", StringComparison.Ordinal)) {
					gameRegistryId = $"mod/{gameRegistryId}";
				}
				if (!gameRegistryId.EndsWith(".mod", StringComparison.Ordinal)) {
					gameRegistryId = $"{gameRegistryId}.mod";
				}

				string dirPath;
				if (Path.IsPathRooted(playsetModPath)) {
					dirPath = playsetModPath;
				} else {
					dirPath = Path.Combine(gameDocsDirectory, gameRegistryId);
				}

				mod = AddModToDb(dbContext, playsetModName, gameRegistryId, dirPath);
				AddModToPlayset(dbContext, mod, playsetId);
			}
		}
	}

	// Returns saved mod.
	private Mod AddModToDb(LauncherDbContext dbContext, string modName, string gameRegistryId, string dirPath) {
		logger.Debug($"Saving mod \"{modName}\" to DB...");

		var mod = new Mod {
			Id = Guid.NewGuid().ToString(),
			Status = "ready_to_play",
			Source = "local",
			Version = "1",
			GameRegistryId = gameRegistryId,
			Name = modName,
			DirPath = dirPath,
		};
		dbContext.Mods.Add(mod);
		dbContext.SaveChanges();

		return mod;
	}

	private static void AddModToPlayset(LauncherDbContext dbContext, Mod mod, string playsetId) {
		var playsetMod = new PlaysetsMod {
			PlaysetId = playsetId,
			Mod = mod,
		};
		dbContext.PlaysetsMods.Add(playsetMod);
		dbContext.SaveChanges();
	}

	// Loads playset info generated by converter backend.
	private OrderedDictionary<string, string> LoadPlaysetInfo() {
		logger.Debug("Loading playset info from converter backend...");
		var toReturn = new OrderedDictionary<string, string>(StringComparer.Ordinal);

		var filePath = Path.Combine(config.ConverterFolder, "playset_info.txt");
		if (!File.Exists(filePath)) {
			return toReturn;
		}

		var parser = new Parser();
		parser.RegisterRegex(CommonRegexes.QuotedString, (reader, modName) => {
			var normalizedModName = NormalizePlaysetInfoString(modName);
			var modPath = NormalizePlaysetInfoString(reader.GetStringOfItem().ToString());
			toReturn.Add(normalizedModName, modPath);
		});
		parser.ParseFile(filePath);
		return toReturn;
	}

	private static string NormalizePlaysetInfoString(string value) {
		return value.RemQuotes().Replace("\\\"", "\"");
	}

	private void DeactivateCurrentPlayset(LauncherDbContext dbContext) {
		logger.Debug("Deactivating currently active playset...");
		dbContext.Playsets
			.Where(p => p.IsActive == true)
			.ExecuteUpdate(setters => setters.SetProperty(p => p.IsActive, false));
	}
}