using commonItems;
using Fronter.Models;
using Fronter.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace Fronter.Tests.Services;

[Collection("Sequential")]
[CollectionDefinition("Sequential", DisableParallelization = true)]
public class UpdateCheckerTests {
	private const string TestImperatorToCK3CommitIdTxtPath = "UpdateChecker/commit_id.txt";
	private const string ImperatorToCK3CommitUrl = "https://paradoxgameconverters.com/commit_ids/ImperatorToCK3.txt";

	[Fact]
	public async Task IncorrectCommitIdTxtPathIsLogged() {
		const string wrongCommitIdTxtPath = "missingFile.txt";

		var (isUpdateAvailable, consoleOutput) = await CaptureUpdateCheckOutput(
			() => UpdateChecker.IsUpdateAvailable(wrongCommitIdTxtPath, ImperatorToCK3CommitUrl));

		Assert.False(isUpdateAvailable);
		Assert.Contains($"File \"{wrongCommitIdTxtPath}\" does not exist!", consoleOutput);
	}

	[Fact]
	public async Task IncorrectCommitIdUrlIsLogged() {
		const string wrongCommitIdUrl = "https://paradoxgameconverters.com/wrong_url";

		var (isUpdateAvailable, consoleOutput) = await CaptureUpdateCheckOutput(
			() => UpdateChecker.IsUpdateAvailable(TestImperatorToCK3CommitIdTxtPath, wrongCommitIdUrl));

		Assert.False(isUpdateAvailable);
		// The real server may answer with any non-success status code, or the request may fail
		// outright, depending on the platform and network. Only the logged prefix is guaranteed.
		Assert.Contains($"Failed to get commit id from \"{wrongCommitIdUrl}\";", consoleOutput);
	}

	[Fact]
	public async Task CommitIdFetchFailureStatusCodeIsLogged() {
		const string commitIdUrl = "https://paradoxgameconverters.com/commit_ids/missing.txt";
		var httpMessageHandler = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound));
		using var httpClient = new HttpClient(httpMessageHandler) { Timeout = TimeSpan.FromMinutes(5) };

		var (isUpdateAvailable, consoleOutput) = await CaptureUpdateCheckOutput(
			() => UpdateChecker.IsUpdateAvailable(TestImperatorToCK3CommitIdTxtPath, commitIdUrl, httpClient));

		Assert.False(isUpdateAvailable);
		Assert.Contains($"Failed to get commit id from \"{commitIdUrl}\"; status code: NotFound!", consoleOutput);
	}

	[Fact]
	public async Task UpdateCheckerCanFindUpdate() {
		bool isUpdateAvailable = await UpdateChecker.IsUpdateAvailable(TestImperatorToCK3CommitIdTxtPath,
			ImperatorToCK3CommitUrl);
		Assert.True(isUpdateAvailable);
	}

	[Fact]
	public async Task LatestReleaseInfoIsDownloaded() {
		var releaseInfo = new {
			body = "Bug fixes and improvements.",
			name = "1.2.3",
			tag_name = "1.2.3",
			assets = new[] {
				new {
					name = "ImperatorToCK3-win-x64.exe",
					browser_download_url = "https://github.com/ParadoxGameConverters/ImperatorToCK3/releases/download/1.2.3/ImperatorToCK3-win-x64.exe"
				},
				new {
					name = "ImperatorToCK3-win-x64.zip",
					browser_download_url = "https://github.com/ParadoxGameConverters/ImperatorToCK3/releases/download/1.2.3/ImperatorToCK3-win-x64.zip"
				},
				new {
					name = "ImperatorToCK3-linux-x64.tgz",
					browser_download_url = "https://github.com/ParadoxGameConverters/ImperatorToCK3/releases/download/1.2.3/ImperatorToCK3-linux-x64.tgz"
				},
				new {
					name = "ImperatorToCK3-osx-arm64.tgz",
					browser_download_url = "https://github.com/ParadoxGameConverters/ImperatorToCK3/releases/download/1.2.3/ImperatorToCK3-osx-arm64.tgz"
				}
			}
		};

		string releaseInfoJson = JsonSerializer.Serialize(releaseInfo);
		var httpMessageHandler = new MockHttpMessageHandler(_ => {
			var response = new HttpResponseMessage(HttpStatusCode.OK) {
				Content = new StringContent(releaseInfoJson, Encoding.UTF8, "application/json")
			};
			return response;
		});
		using var testHttpClient = new HttpClient(httpMessageHandler) {Timeout = TimeSpan.FromMinutes(5)};
		UpdateInfoModel info = await UpdateChecker.GetLatestReleaseInfo("ImperatorToCK3", testHttpClient);

			Assert.Equal("1.2.3", info.Version);
			Assert.Equal("Bug fixes and improvements.", info.Description);
			Assert.NotNull(info.AssetUrl);
			Assert.StartsWith($"https://github.com/ParadoxGameConverters/ImperatorToCK3/releases/download/{info.Version}/ImperatorToCK3", info.AssetUrl);

		string extension = CommonFunctions.GetExtension(info.AssetUrl);
		if (OperatingSystem.IsWindows()) {
			List<string> expectedExtensions = ["exe", "zip"];
			Assert.Contains(extension, expectedExtensions);
		} else {
			Assert.Equal("tgz", extension);
		}
	}

	[Fact]
	public async Task SemverUpdateInfoAggregatesAllNewerStableReleaseNotes() {
		var releaseInfo = new object[] {
			new {
				body = "Beta fixes that should not be shown.",
				name = "1.3.0-beta.1",
				tag_name = "1.3.0-beta.1",
				prerelease = true,
				draft = false,
				assets = new object[] {
					new {
						name = "ImperatorToCK3-win-x64.exe",
						browser_download_url = "https://github.com/ParadoxGameConverters/ImperatorToCK3/releases/download/1.3.0-beta.1/ImperatorToCK3-win-x64.exe"
					}
				}
			},
			new {
				body = "Stable 1.2.0 changes.",
				name = "Imperator To CK3 1.2.0",
				tag_name = "1.2.0",
				prerelease = false,
				draft = false,
				assets = new object[] {
					new {
						name = "ImperatorToCK3-win-x64.exe",
						browser_download_url = "https://github.com/ParadoxGameConverters/ImperatorToCK3/releases/download/1.2.0/ImperatorToCK3-win-x64.exe"
					},
					new {
						name = "ImperatorToCK3-win-x64.zip",
						browser_download_url = "https://github.com/ParadoxGameConverters/ImperatorToCK3/releases/download/1.2.0/ImperatorToCK3-win-x64.zip"
					},
					new {
						name = "ImperatorToCK3-linux-x64.tgz",
						browser_download_url = "https://github.com/ParadoxGameConverters/ImperatorToCK3/releases/download/1.2.0/ImperatorToCK3-linux-x64.tgz"
					},
					new {
						name = "ImperatorToCK3-osx-arm64.tgz",
						browser_download_url = "https://github.com/ParadoxGameConverters/ImperatorToCK3/releases/download/1.2.0/ImperatorToCK3-osx-arm64.tgz"
					}
				}
			},
			new {
				body = "Stable 1.1.0 changes.",
				name = "Imperator To CK3 1.1.0",
				tag_name = "v1.1.0",
				prerelease = false,
				draft = false,
				assets = new object[] {
					new {
						name = "ImperatorToCK3-win-x64.exe",
						browser_download_url = "https://github.com/ParadoxGameConverters/ImperatorToCK3/releases/download/1.1.0/ImperatorToCK3-win-x64.exe"
					}
				}
			},
			new {
				body = "Initial release notes.",
				name = "1.0.0",
				tag_name = "1.0.0",
				prerelease = false,
				draft = false,
				assets = Array.Empty<object>()
			}
		};

		using var testHttpClient = CreateTestHttpClient(releaseInfo);
		UpdateInfoModel info = await UpdateChecker.GetAvailableSemverUpdateInfo("ImperatorToCK3", new Version(1, 0, 0), testHttpClient);

		Assert.Equal("1.2.0", info.Version);
		Assert.NotNull(info.AssetUrl);
		Assert.Contains("Version 1.2.0", info.Description);
		Assert.Contains("Stable 1.2.0 changes.", info.Description);
		Assert.Contains("Version v1.1.0", info.Description);
		Assert.Contains("Stable 1.1.0 changes.", info.Description);
		Assert.DoesNotContain("Beta fixes that should not be shown.", info.Description);

		string extension = CommonFunctions.GetExtension(info.AssetUrl);
		if (OperatingSystem.IsWindows()) {
			List<string> expectedExtensions = ["exe", "zip"];
			Assert.Contains(extension, expectedExtensions);
		} else {
			Assert.Equal("tgz", extension);
		}
	}

	[Fact]
	public async Task SemverUpdateInfoIgnoresPrereleaseOnlyReleases() {
		var releaseInfo = new object[] {
			new {
				body = "Still unstable.",
				name = "1.3.0-beta.1",
				tag_name = "1.3.0-beta.1",
				prerelease = true,
				draft = false,
				assets = new object[] {
					new {
						name = "ImperatorToCK3-win-x64.exe",
						browser_download_url = "https://github.com/ParadoxGameConverters/ImperatorToCK3/releases/download/1.3.0-beta.1/ImperatorToCK3-win-x64.exe"
					}
				}
			},
			new {
				body = "Draft release.",
				name = "1.2.0",
				tag_name = "1.2.0",
				prerelease = false,
				draft = true,
				assets = Array.Empty<object>()
			}
		};

		using var testHttpClient = CreateTestHttpClient(releaseInfo);
		UpdateInfoModel info = await UpdateChecker.GetAvailableSemverUpdateInfo("ImperatorToCK3", new Version(1, 0, 0), testHttpClient);

		Assert.Null(info.Version);
		Assert.Null(info.Description);
		Assert.Null(info.AssetUrl);
	}

	[Fact]
	public async Task SemverUpdateInfoFollowsGitHubPaginationHeaders() {
		const string firstPageUrl = "https://api.github.com/repos/ParadoxGameConverters/ImperatorToCK3/releases?per_page=100";
		const string secondPageUrl = "https://api.github.com/repos/ParadoxGameConverters/ImperatorToCK3/releases?per_page=100&page=2";

		var firstPageReleaseInfo = new object[] {
			new {
				body = "Stable 1.2.0 changes.",
				name = "Imperator To CK3 1.2.0",
				tag_name = "1.2.0",
				prerelease = false,
				draft = false,
				assets = new object[] {
					new {
						name = "ImperatorToCK3-win-x64.exe",
						browser_download_url = "https://github.com/ParadoxGameConverters/ImperatorToCK3/releases/download/1.2.0/ImperatorToCK3-win-x64.exe"
					},
					new {
						name = "ImperatorToCK3-linux-x64.tgz",
						browser_download_url = "https://github.com/ParadoxGameConverters/ImperatorToCK3/releases/download/1.2.0/ImperatorToCK3-linux-x64.tgz"
					},
					new {
						name = "ImperatorToCK3-osx-arm64.tgz",
						browser_download_url = "https://github.com/ParadoxGameConverters/ImperatorToCK3/releases/download/1.2.0/ImperatorToCK3-osx-arm64.tgz"
					}
				}
			}
		};

		var secondPageReleaseInfo = new object[] {
			new {
				body = "Stable 1.1.0 changes from page 2.",
				name = "Imperator To CK3 1.1.0",
				tag_name = "1.1.0",
				prerelease = false,
				draft = false,
				assets = Array.Empty<object>()
			}
		};

		var firstPageJson = JsonSerializer.Serialize(firstPageReleaseInfo);
		var secondPageJson = JsonSerializer.Serialize(secondPageReleaseInfo);

		var requestCount = 0;
		var httpMessageHandler = new MockHttpMessageHandler(request => {
			requestCount++;
			var requestUri = request.RequestUri?.ToString();

			if (string.Equals(requestUri, firstPageUrl, StringComparison.Ordinal)) {
				var response = new HttpResponseMessage(HttpStatusCode.OK) {
					Content = new StringContent(firstPageJson, Encoding.UTF8, "application/json")
				};
				response.Headers.TryAddWithoutValidation("Link", $"<{secondPageUrl}>; rel=\"next\"");
				return response;
			}

			if (string.Equals(requestUri, secondPageUrl, StringComparison.Ordinal)) {
				return new HttpResponseMessage(HttpStatusCode.OK) {
					Content = new StringContent(secondPageJson, Encoding.UTF8, "application/json")
				};
			}

			return new HttpResponseMessage(HttpStatusCode.NotFound);
		});

		using var testHttpClient = new HttpClient(httpMessageHandler) { Timeout = TimeSpan.FromMinutes(5) };
		UpdateInfoModel info = await UpdateChecker.GetAvailableSemverUpdateInfo("ImperatorToCK3", new Version(1, 0, 0), testHttpClient);

		Assert.Equal(2, requestCount);
		Assert.Equal("1.2.0", info.Version);
		Assert.NotNull(info.AssetUrl);
		Assert.Contains("Stable 1.2.0 changes.", info.Description);
		Assert.Contains("Stable 1.1.0 changes from page 2.", info.Description);
	}

	private static async Task<(bool IsUpdateAvailable, string ConsoleOutput)> CaptureUpdateCheckOutput(Func<Task<bool>> updateCheck) {
		var originalOut = Console.Out;
		var stringWriter = new StringWriter();
		Console.SetOut(stringWriter);
		try {
			LoggingConfigurator.ConfigureLogging(useConsole: true);
			bool isUpdateAvailable = await updateCheck();
			return (isUpdateAvailable, stringWriter.ToString());
		} finally {
			Console.SetOut(originalOut);
		}
	}

	private static HttpClient CreateTestHttpClient<T>(T payload) {
		string json = JsonSerializer.Serialize(payload);
		var httpMessageHandler = new MockHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) {
			Content = new StringContent(json, Encoding.UTF8, "application/json")
		});
		return new HttpClient(httpMessageHandler) { Timeout = TimeSpan.FromMinutes(5) };
	}

	private sealed class MockHttpMessageHandler : HttpMessageHandler {
		private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

		public MockHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) {
			_responder = responder;
		}

		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) {
			cancellationToken.ThrowIfCancellationRequested();
			return Task.FromResult(_responder(request));
		}
	}
}

public class IsNewerCommitTests {
	[Fact]
	public void DifferentCommitMeansUpdate() {
		Assert.True(UpdateChecker.IsNewerCommit("0f1e2d3c", "a1b2c3d4"));
	}

	[Fact]
	public void SameCommitMeansNoUpdate() {
		Assert.False(UpdateChecker.IsNewerCommit("a1b2c3d4", "a1b2c3d4\n"));
		Assert.False(UpdateChecker.IsNewerCommit(" a1b2c3d4\r\n", "a1b2c3d4"));
	}

	[Fact]
	public void UselessAnswersMeanNoUpdate() {
		Assert.False(UpdateChecker.IsNewerCommit("a1b2c3d4", string.Empty));
		Assert.False(UpdateChecker.IsNewerCommit("a1b2c3d4", " \n"));
		Assert.False(UpdateChecker.IsNewerCommit("a1b2c3d4", "<!DOCTYPE html><title>404</title>"));
	}

	[Fact]
	public void EmptyLocalCommitIdMeansNoUpdate() {
		Assert.False(UpdateChecker.IsNewerCommit(string.Empty, "a1b2c3d4"));
		Assert.False(UpdateChecker.IsNewerCommit("   ", "a1b2c3d4"));
	}
}