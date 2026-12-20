using commonItems;
using Fronter.Models;
using log4net;
using log4net.Core;
using System;
using System.Globalization;

namespace Fronter.Services;

internal static class MessageSlicer {
    private static readonly ILog logger = LogManager.GetLogger("Frontend");

    public static LogLine SliceMessage(string message) {
    	// Strip trailing \r and \n (Windows CRLF or bare \r from tailed logs)
    	message = message.TrimEnd('\r', '\n');

    	ReadOnlySpan<char> span = message.AsSpan();

        int posOpen = span.IndexOf('[');
        if (posOpen < 0) {
    		return new LogLine(DateTime.Now, level: null, message);
    	}

    	// Search for ] starting from posOpen, not from the start of the string,
    	// to avoid matching a ] that precedes the opening bracket.
    	int posCloseRelative = span[posOpen..].IndexOf(']');
    	if (posCloseRelative < 0) {
			return new LogLine(DateTime.Now, level: null, message);
		}
    	int posClose = posOpen + posCloseRelative;

        ReadOnlySpan<char> timestampSpan = span[..posOpen].Trim();
		DateTime timestamp;
		if (IsTimestamp(timestampSpan)) {
			timestamp = DateTime.ParseExact(timestampSpan, "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
		} else {
			timestamp = DateTime.Now;
			var trimmedStart = span.TrimStart();
			if (trimmedStart.IsEmpty || trimmedStart[0] != '[') {
				return new LogLine(timestamp, level: null, message);
			}
		}

		var levelSpan = span.Slice(posOpen + 1, posClose - posOpen - 1);
		Level? level = GetLogLevel(levelSpan);

    	// Message follows ] and an optional single space.
    	int msgStart = posClose + 1;
    	if (msgStart < message.Length && message[msgStart] == ' ') {
    		msgStart++;
		}
    	string msg = msgStart < message.Length ? message[msgStart..] : string.Empty;

        return new LogLine(timestamp, level, msg);
	}

    private static Level GetLogLevel(ReadOnlySpan<char> levelSpan) {
		// Map common levels without allocations.
		// For optimal performance, order by expected frequency.
		if (levelSpan.Equals("DEBUG".AsSpan(), StringComparison.OrdinalIgnoreCase)) {
			return Level.Debug;
		}
		if (levelSpan.Equals("INFO".AsSpan(), StringComparison.OrdinalIgnoreCase)) {
			return Level.Info;
		}
		if (levelSpan.Equals("PROGRESS".AsSpan(), StringComparison.OrdinalIgnoreCase)) {
			return LogExtensions.ProgressLevel;
		}
		if (levelSpan.Equals("WARN".AsSpan(), StringComparison.OrdinalIgnoreCase)) {
			return Level.Warn;
		}
		if (levelSpan.Equals("NOTICE".AsSpan(), StringComparison.OrdinalIgnoreCase)) {
			return Level.Notice;
		}
		if (levelSpan.Equals("ERROR".AsSpan(), StringComparison.OrdinalIgnoreCase)) {
			return Level.Error;
		}
		if (levelSpan.Equals("FATAL".AsSpan(), StringComparison.OrdinalIgnoreCase)) {
			return Level.Fatal;
		}
		if (levelSpan.Equals("WARNING".AsSpan(), StringComparison.OrdinalIgnoreCase)) {
			return Level.Warn;
		}

		string levelKey = new(levelSpan);
		var level = LogManager.GetRepository().LevelMap[levelKey];
        if (level == null) {
            logger.Warn($"Unknown log level: {levelKey}");
            level = Level.Debug;
        }

        return level;
    }

    private static bool IsTimestamp(ReadOnlySpan<char> s) {
        // Fast check for format: yyyy-MM-dd HH:mm:ss (length 19)
        if (s.Length != 19) return false;
        return HasDatePart(s) && HasTimePart(s);
    }

    private static bool HasDatePart(ReadOnlySpan<char> s) {
        return FourDigits(s[0], s[1], s[2], s[3])
            && s[4] == '-'
            && TwoDigits(s[5], s[6])
            && s[7] == '-'
            && TwoDigits(s[8], s[9]);
    }

    private static bool HasTimePart(ReadOnlySpan<char> s) {
        return s[10] == ' '
            && TwoDigits(s[11], s[12])
            && s[13] == ':'
            && TwoDigits(s[14], s[15])
            && s[16] == ':'
            && TwoDigits(s[17], s[18]);
    }

    private static bool FourDigits(char a, char b, char c, char d) {
        return (uint)(a - '0') <= 9u
            && (uint)(b - '0') <= 9u
            && (uint)(c - '0') <= 9u
            && (uint)(d - '0') <= 9u;
    }

    private static bool TwoDigits(char a, char b) {
        return (uint)(a - '0') <= 9u && (uint)(b - '0') <= 9u;
    }
}