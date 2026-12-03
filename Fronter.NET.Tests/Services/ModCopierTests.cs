using Fronter.Models.Configuration;
using Fronter.Services;
using Microsoft.Data.Sqlite;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Xunit;

namespace Fronter.Tests.Services;

public class ModCopierTests {
	[Fact]
	public void LoadPlaysetInfo_UnquotesModNamesContainingQuotes() {
		var tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
		Directory.CreateDirectory(tempDir);

		try {
			var config = new Config();
			SetConverterFolder(config, tempDir);
			File.WriteAllText(Path.Combine(tempDir, "playset_info.txt"), "\"More \\\"This is you\\\" Flavor\"=\"mod/more_this_is_you_flavor.mod\"");

			var playsetInfo = InvokeLoadPlaysetInfo(new ModCopier(config));
			var entry = playsetInfo.Single();

			Assert.Equal("More \"This is you\" Flavor", entry.Key);
			Assert.Equal("mod/more_this_is_you_flavor.mod", entry.Value);
		} finally {
			Cleanup(tempDir);
		}
	}

	[Fact]
	public void LoadPlaysetInfo_ParsesQuotedAndRelativeModEntries() {
		var tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
		Directory.CreateDirectory(tempDir);

		try {
			var config = new Config();
			SetConverterFolder(config, tempDir);
			var playsetInfoContent = string.Join(Environment.NewLine,
				"\"More \\\"This is you\\\" Flavor\"=\"C:/Program Files (x86)/Steam/steamapps/workshop/content/1158310/3338373660\"",
				"\"Converted - test_save\"=\"test_save\"");
			File.WriteAllText(Path.Combine(tempDir, "playset_info.txt"), playsetInfoContent);

			var playsetInfo = InvokeLoadPlaysetInfo(new ModCopier(config));

			Assert.Equal(2, playsetInfo.Count);
			Assert.Equal("C:/Program Files (x86)/Steam/steamapps/workshop/content/1158310/3338373660", playsetInfo["More \"This is you\" Flavor"]);
			Assert.Equal("test_save", playsetInfo["Converted - test_save"]);
		} finally {
			Cleanup(tempDir);
		}
	}

	[Fact]
	public void SetUpPlayset_WorksWhenCoverImageColumnsAreMissing() {
		var tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
		var gameDocsDir = Path.Combine(tempDir, "docs");
		var targetGameModsDir = Path.Combine(gameDocsDir, "mod");
		var converterDir = Path.Combine(tempDir, "converter");
		Directory.CreateDirectory(targetGameModsDir);
		Directory.CreateDirectory(converterDir);

		try {
			var config = new Config();
			SetConverterFolder(config, converterDir);
			var targetGameFolder = config.RequiredFolders.First(f =>
				string.Equals(f.Name, "targetGameModPath", StringComparison.OrdinalIgnoreCase));
			targetGameFolder.Value = targetGameModsDir;

			var dbPath = Path.Combine(gameDocsDir, "launcher-v2.sqlite");
			CreateLauncherDbWithoutCoverColumns(dbPath);

			var modCopier = new ModCopier(config);
			var targetModName = "testmod";
			var destModFolder = Path.Combine(targetGameModsDir, targetModName);

			InvokeSetUpPlayset(modCopier, targetGameModsDir, targetModName, destModFolder);
			AssertPlaysetCreated(dbPath, $"{config.Name}: {targetModName}");

			// Running SetUpPlayset again should update the existing playset instead of failing.
			InvokeSetUpPlayset(modCopier, targetGameModsDir, targetModName, destModFolder);
			AssertPlaysetCreated(dbPath, $"{config.Name}: {targetModName}");
		} finally {
			// Release pooled SQLite connections (from LauncherDbContext) that may still hold the database file open.
			SqliteConnection.ClearAllPools();
			Cleanup(tempDir);
		}
	}

	private static void InvokeSetUpPlayset(ModCopier modCopier, string targetModsDirectory, string targetModName, string destModFolder) {
		var method = typeof(ModCopier).GetMethod("SetUpPlayset", BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.NotNull(method);
		method.Invoke(modCopier, new object[] { targetModsDirectory, targetModName, destModFolder });
	}

	private static void AssertPlaysetCreated(string dbPath, string expectedPlaysetName) {
		using var connection = new SqliteConnection($"Data Source={dbPath};Pooling=False");
		connection.Open();

		var countCommand = connection.CreateCommand();
		countCommand.CommandText = "SELECT COUNT(*) FROM playsets;";
		Assert.Equal(1L, countCommand.ExecuteScalar());

		var nameCommand = connection.CreateCommand();
		nameCommand.CommandText = "SELECT name, isActive FROM playsets;";
		using var reader = nameCommand.ExecuteReader();
		Assert.True(reader.Read());
		Assert.Equal(expectedPlaysetName, reader.GetString(0));
		Assert.Equal(1L, reader.GetInt64(1));
	}

	private static void CreateLauncherDbWithoutCoverColumns(string dbPath) {
		using var connection = new SqliteConnection($"Data Source={dbPath};Pooling=False");
		connection.Open();

		var createTableCommand = connection.CreateCommand();
		createTableCommand.CommandText = """
			CREATE TABLE "playsets" (
				"id" char(36) NOT NULL,
				"name" varchar(255) NOT NULL,
				"isActive" boolean,
				"loadOrder" varchar(255),
				"pdxId" INT,
				"pdxUserId" char(36),
				"createdOn" datetime NOT NULL,
				"updatedOn" datetime,
				"syncedOn" datetime,
				"deprecatedLastServerChecksum" varchar(255),
				"isRemoved" boolean DEFAULT false,
				"hasNotApprovedChanges" boolean DEFAULT '0',
				"syncState" varchar(255),
				"state" varchar(255) DEFAULT 'private' NOT NULL,
				"owned" boolean DEFAULT '1' NOT NULL,
				"author" varchar(255) DEFAULT '' NOT NULL,
				"subscribersCount" integer DEFAULT '0' NOT NULL,
				"ratingsCount" integer DEFAULT '0' NOT NULL,
				"description" varchar(255) DEFAULT '',
				"offDisk" boolean DEFAULT '0' NOT NULL,
				"version" varchar(255),
				"lastSyncAttemptAt" datetime
			);
			CREATE TABLE "mods" (
				"id" char(36) NOT NULL,
				"pdxId" varchar(255),
				"steamId" varchar(255),
				"gameRegistryId" varchar(255),
				"name" varchar(255),
				"displayName" varchar(255),
				"descriptionDeprecated" varchar(255),
				"thumbnailUrl" varchar(255),
				"thumbnailPath" varchar(255),
				"version" varchar(255),
				"tags" json,
				"requiredVersion" varchar(255),
				"arch" varchar(255),
				"os" varchar(255),
				"repositoryPath" varchar(255),
				"dirPath" varchar(255),
				"archivePath" varchar(255),
				"status" varchar(255) NOT NULL,
				"source" varchar(255) NOT NULL,
				"cause" varchar(255),
				"timeUpdated" integer,
				"isNew" boolean,
				"createdDate" datetime,
				"subscribedDate" datetime,
				"size" integer,
				"metadataId" varchar(255),
				"remotePdxId" varchar(255),
				"remoteSteamId" varchar(255),
				"metadataVersion" varchar(255),
				"metadataStatus" varchar(255) DEFAULT 'not_applied',
				"metadataGameId" varchar(255),
				"descriptionPdx" varchar(255),
				"descriptionSteam" varchar(255),
				"shortDescriptionPdx" varchar(255),
				"keepLatest" boolean DEFAULT '1',
				"userVersion" boolean,
				"remotePdxUserId" varchar(255),
				"remoteSteamUserId" varchar(255)
			);
			CREATE TABLE "playsets_mods" (
				"playsetId" char(36) NOT NULL,
				"modId" char(36) NOT NULL,
				"enabled" boolean DEFAULT '1',
				"position" integer
			);
			""";
		createTableCommand.ExecuteNonQuery();
	}

	private static void CreateDbWithActivePlaysetButNoPlaysetsMods(string dbPath) {
		CreateLauncherDbWithoutCoverColumns(dbPath);
		using var connection = new SqliteConnection($"Data Source={dbPath};Pooling=False");
		connection.Open();
		var cmd = connection.CreateCommand();
		cmd.CommandText = "DROP TABLE \"playsets_mods\";";
		cmd.ExecuteNonQuery();
		cmd.CommandText = """
			INSERT INTO playsets(id, name, isActive, createdOn, isRemoved, hasNotApprovedChanges, state, author, subscribersCount, ratingsCount, description, offDisk, owned)
			VALUES ('existing-id', 'My usual mods', 1, '1234567890000', 0, 0, 'private', '', 0, 0, '', 0, 1);
			""";
		cmd.ExecuteNonQuery();
	}

	[Fact]
	public void SetUpPlayset_RollsBackOnPartialFailure() {
		// A DB without the playsets_mods table: the playset insert succeeds, but linking the mod fails.
		// With a transaction the whole operation must be rolled back — no orphan playset row and the
		// original active playset must remain active.
		var tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
		var gameDocsDir = Path.Combine(tempDir, "docs");
		var targetGameModsDir = Path.Combine(gameDocsDir, "mod");
		var converterDir = Path.Combine(tempDir, "converter");
		Directory.CreateDirectory(targetGameModsDir);
		Directory.CreateDirectory(converterDir);

		try {
			var config = new Config();
			SetConverterFolder(config, converterDir);
			var targetGameFolder = config.RequiredFolders.First(f =>
				string.Equals(f.Name, "targetGameModPath", StringComparison.OrdinalIgnoreCase));
			targetGameFolder.Value = targetGameModsDir;

			var dbPath = Path.Combine(gameDocsDir, "launcher-v2.sqlite");
			CreateDbWithActivePlaysetButNoPlaysetsMods(dbPath);

			var modCopier = new ModCopier(config);
			InvokeSetUpPlayset(modCopier, targetGameModsDir, "MyMod", targetGameModsDir);

			using var connection = new SqliteConnection($"Data Source={dbPath};Pooling=False");
			connection.Open();

			var countCmd = connection.CreateCommand();
			countCmd.CommandText = "SELECT COUNT(*) FROM playsets WHERE name != 'My usual mods'";
			Assert.Equal(0L, countCmd.ExecuteScalar());

			var activeCmd = connection.CreateCommand();
			activeCmd.CommandText = "SELECT isActive FROM playsets WHERE name = 'My usual mods'";
			Assert.Equal(1L, activeCmd.ExecuteScalar());
		} finally {
			SqliteConnection.ClearAllPools();
			Cleanup(tempDir);
		}
	}

	[Fact]
	public void SetUpPlayset_DoesNotThrowWithCorruptDatabase() {
		var tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
		var gameDocsDir = Path.Combine(tempDir, "docs");
		var targetGameModsDir = Path.Combine(gameDocsDir, "mod");
		var converterDir = Path.Combine(tempDir, "converter");
		Directory.CreateDirectory(targetGameModsDir);
		Directory.CreateDirectory(converterDir);

		try {
			var config = new Config();
			SetConverterFolder(config, converterDir);
			var targetGameFolder = config.RequiredFolders.First(f =>
				string.Equals(f.Name, "targetGameModPath", StringComparison.OrdinalIgnoreCase));
			targetGameFolder.Value = targetGameModsDir;

			File.WriteAllText(Path.Combine(gameDocsDir, "launcher-v2.sqlite"), "this is not a database");

			var modCopier = new ModCopier(config);
			// Must not throw; the error is logged internally.
			InvokeSetUpPlayset(modCopier, targetGameModsDir, "MyMod", targetGameModsDir);
		} finally {
			SqliteConnection.ClearAllPools();
			Cleanup(tempDir);
		}
	}

	private static OrderedDictionary<string, string> InvokeLoadPlaysetInfo(ModCopier modCopier) {
		var method = typeof(ModCopier).GetMethod("LoadPlaysetInfo", BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.NotNull(method);

		return Assert.IsType<OrderedDictionary<string, string>>(method.Invoke(modCopier, null));
	}

	private static void SetConverterFolder(Config config, string converterFolder) {
		var field = typeof(Config).GetField("<ConverterFolder>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
		Assert.NotNull(field);
		field.SetValue(config, converterFolder);
	}

	private static void Cleanup(string path) {
		if (!Directory.Exists(path)) {
			return;
		}

		Directory.Delete(path, recursive: true);
	}
}

public class DetermineTargetModNameTests {
	[Fact]
	public void ModIsNamedAfterOutputNameOption() {
		var config = new Config();
		var outputNameOption = config.Options.First(o => o.Name == "output_name");
		outputNameOption.SetValue("My World-1");

		var modCopier = new ModCopier(config);
		Assert.Equal("My_World_1", modCopier.DetermineTargetModName());
	}

	[Fact]
	public void ModIsNamedAfterSaveGameStem() {
		var tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
		Directory.CreateDirectory(Path.Combine(tempDir, "saves"));
		var saveFile = Path.Combine(tempDir, "saves", "Croatia 1444-11-11.eu5");
		File.WriteAllText(saveFile, string.Empty);

		try {
			var config = new Config();
			var outputNameOption = config.Options.First(o => o.Name == "output_name");
			outputNameOption.SetValue(string.Empty);
			config.RequiredFiles.First(f => f.Name == "SaveGame").Value = saveFile;

			var modCopier = new ModCopier(config);
			Assert.Equal("Croatia_1444_11_11", modCopier.DetermineTargetModName());
		} finally {
			if (Directory.Exists(tempDir)) {
				Directory.Delete(tempDir, recursive: true);
			}
		}
	}

	[Fact]
	public void NoNameWithoutOutputNameOrSave() {
		var config = new Config();
		var outputNameOption = config.Options.First(o => o.Name == "output_name");
		outputNameOption.SetValue(string.Empty);
		config.RequiredFiles.First(f => f.Name == "SaveGame").Value = string.Empty;

		var modCopier = new ModCopier(config);
		Assert.Null(modCopier.DetermineTargetModName());
	}

	[Fact]
	public void NoNameWhenSaveIsGone() {
		var tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
		Directory.CreateDirectory(tempDir);
		var saveFile = Path.Combine(tempDir, "gone.eu5");
		File.WriteAllText(saveFile, string.Empty); // create so the value setter accepts it

		try {
			var config = new Config();
			var outputNameOption = config.Options.First(o => o.Name == "output_name");
			outputNameOption.SetValue(string.Empty);
			config.RequiredFiles.First(f => f.Name == "SaveGame").Value = saveFile;
			File.Delete(saveFile); // remove so DetermineTargetModName sees a gone save

			var modCopier = new ModCopier(config);
			Assert.Null(modCopier.DetermineTargetModName());
		} finally {
			if (Directory.Exists(tempDir)) {
				Directory.Delete(tempDir, recursive: true);
			}
		}
	}
}