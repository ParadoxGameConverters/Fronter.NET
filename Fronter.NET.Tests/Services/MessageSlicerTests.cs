using Fronter.Services;
using log4net.Core;
using System;
using Xunit;

namespace Fronter.Tests.Services;

public class MessageSlicerTests {
	[Fact]
	public void MessageIsCorrectlySliced() {
		const string message = "2000-06-06 15:23:33 [ALERT] test message";
		var logLine = MessageSlicer.SliceMessage(message);

		Assert.Equal("2000-06-06 15:23:33", actual: logLine.Timestamp.ToString("yyyy-MM-dd HH:mm:ss"));
		Assert.Equal(Level.Alert, logLine.Level);
		Assert.Equal("test message", logLine.Message);
	}

	[Theory]
	[InlineData("2000-06-06 15:23:33 [DEBUG] debug message", "DEBUG", "debug message")]
	[InlineData("2000-06-06 15:23:33 [INFO] info message", "INFO", "info message")]
	[InlineData("2000-06-06 15:23:33 [WARN] warning message", "WARN", "warning message")]
	[InlineData("2000-06-06 15:23:33 [NOTICE] notice message", "NOTICE", "notice message")]
	[InlineData("2000-06-06 15:23:33 [ERROR] error message", "ERROR", "error message")]
	[InlineData("2000-06-06 15:23:33 [FATAL] fatal message", "FATAL", "fatal message")]
	[InlineData("2000-06-06 15:23:33 [PROGRESS] 25%", "PROGRESS", "25%")]
	public void SliceMessage_ParsesKnownLevels(string message, string expectedLevelName, string expectedText) {
		var logLine = MessageSlicer.SliceMessage(message);

		Assert.NotNull(logLine.Level);
		Assert.Equal(expectedLevelName, logLine.Level.Name);
		Assert.Equal(expectedText, logLine.Message);
		Assert.Equal("2000-06-06 15:23:33", logLine.Timestamp.ToString("yyyy-MM-dd HH:mm:ss"));
	}

	[Fact]
	public void SliceMessage_WithoutTimestamp_StillParsesLevelAndMessage() {
		var logLine = MessageSlicer.SliceMessage("[WARNING] keep going");

		Assert.Equal(Level.Warn, logLine.Level);
		Assert.Equal("keep going", logLine.Message);
		Assert.True(logLine.Timestamp <= DateTime.Now);
	}

	[Fact]
	public void SliceMessage_WithoutBracketedLevel_ReturnsOriginalText() {
		var message = "plain log line without a level prefix";
		var logLine = MessageSlicer.SliceMessage(message);

		Assert.Null(logLine.Level);
		Assert.Equal(message, logLine.Message);
	}

	[Fact]
	public void StandardLineIsSlicedIntoTimestampLevelAndMessage() {
		var logLine = MessageSlicer.SliceMessage("2026-12-03 11:00:00 [WARNING] Province 12 has no owner.");

		Assert.Equal("2026-12-03 11:00:00", logLine.Timestamp.ToString("yyyy-MM-dd HH:mm:ss"));
		Assert.Equal(Level.Warn, logLine.Level);
		Assert.Equal("Province 12 has no owner.", logLine.Message);
	}

	[Theory]
	[InlineData("2026-12-03 11:00:00 [INFO] x", "INFO")]
	[InlineData("2026-12-03 11:00:00 [WARNING] x", "WARN")]
	[InlineData("2026-12-03 11:00:00 [WARN] x", "WARN")]
	[InlineData("2026-12-03 11:00:00 [ERROR] x", "ERROR")]
	[InlineData("2026-12-03 11:00:00 [NOTICE] x", "NOTICE")]
	[InlineData("2026-12-03 11:00:00 [DEBUG] x", "DEBUG")]
	public void EveryLogLevelIsRecognized(string message, string expectedLevelName) {
		var logLine = MessageSlicer.SliceMessage(message);
		Assert.NotNull(logLine.Level);
		Assert.Equal(expectedLevelName, logLine.Level.Name);
	}

	[Fact]
	public void UnknownLevelIsTreatedAsDebug() {
		var logLine = MessageSlicer.SliceMessage("2026-12-03 11:00:00 [CHATTER] x");
		Assert.Equal(Level.Debug, logLine.Level);
	}

	[Fact]
	public void PaddedLevelIsTolerated() {
		// commonItems right-aligns the level: "    [ERROR]", "   [NOTICE]", "     [INFO]".
		var logLine = MessageSlicer.SliceMessage("2026-12-03 11:00:00    [ERROR] Boom.");

		Assert.Equal(Level.Error, logLine.Level);
		Assert.Equal("Boom.", logLine.Message);
	}

	[Fact]
	public void VersionDumpIsKeptVerbatim() {
		const string input = "************ Converter v1.0 [built 2026-12-03] ************";
		var logLine = MessageSlicer.SliceMessage(input);

		// No timestamp in source → level is null (inherits from previous in the log grid)
		Assert.Null(logLine.Level);
		Assert.Equal(input, logLine.Message);
	}

	[Fact]
	public void ForeignLineIsKeptVerbatim() {
		const string input = "Exception in thread main [java.lang.NullPointerException]";
		var logLine = MessageSlicer.SliceMessage(input);

		Assert.Null(logLine.Level);
		Assert.Equal(input, logLine.Message);
	}

	[Fact]
	public void UnclosedBracketIsKeptVerbatim() {
		const string input = "2026-12-03 11:00:00 [ERROR something broke";
		var logLine = MessageSlicer.SliceMessage(input);

		Assert.Null(logLine.Level);
		Assert.Equal(input, logLine.Message);
	}

	[Fact]
	public void LevelWithoutMessageDoesNotCrash() {
		var logLine = MessageSlicer.SliceMessage("2026-12-03 11:00:00 [INFO]");

		Assert.Equal(Level.Info, logLine.Level);
		Assert.Equal(string.Empty, logLine.Message);
	}

	[Fact]
	public void LevelWithoutSpaceBeforeMessageKeepsWholeMessage() {
		var logLine = MessageSlicer.SliceMessage("2026-12-03 11:00:00 [NOTICE]Done.");

		Assert.Equal("Done.", logLine.Message);
	}

	[Fact]
	public void CarriageReturnIsStripped() {
		Assert.Equal("Windows line.", MessageSlicer.SliceMessage("2026-12-03 11:00:00 [INFO] Windows line.\r").Message);
		Assert.Equal("not standard", MessageSlicer.SliceMessage("not standard\r").Message);
	}

	[Fact]
	public void EmptyLineYieldsEmptyMessage() {
		var logLine = MessageSlicer.SliceMessage(string.Empty);

		Assert.Equal(string.Empty, logLine.Message);
	}
}