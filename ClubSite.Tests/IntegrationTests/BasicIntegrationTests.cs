// Copyright (C) axuno gGmbH and Contributors.
// This software may be modified and distributed under the terms
// of the MIT license. See the LICENSE file for details.
// https://github.com/axuno/ClubSite

using System.Diagnostics;
using System.Xml.Linq;
using FluentAssertions;
using Microsoft.Playwright;
using NUnit.Framework;

namespace ClubSite.Tests.IntegrationTests;

[TestFixture]
[Category("Integration")]
public class BasicIntegrationTests : IntegrationTestBase
{
    private readonly HttpClient _client = new();
    private readonly MailDirectory _mailDirectory = new();
    private Process _appProcess;
    private IReadOnlyList<string> _sitemapPaths = [];

    [OneTimeSetUp]
    public async Task StartApplicationAndLoadSitemap()
    {
        var solutionDirectory = IntegrationTestHelpers.FindSolutionDirectory();
        var projectPath = Path.Combine(solutionDirectory, "ClubSite", "ClubSite.csproj");
        BaseUrl = $"http://127.0.0.1:{IntegrationTestHelpers.GetFreePort()}";
        _mailDirectory.Clear();

        _appProcess = Process.Start(new ProcessStartInfo
        {
            FileName = "dotnet",
            Arguments = $"run --project \"{projectPath}\" --no-build --urls {BaseUrl}",
            WorkingDirectory = solutionDirectory,
            UseShellExecute = false,
            Environment =
            {
                ["ASPNETCORE_ENVIRONMENT"] = "Development",
                ["MailSettings__Sender__File__Path"] = _mailDirectory.DirectoryPath
            }
        }) ?? throw new InvalidOperationException("Could not start the ClubSite application.");

        await WaitUntilReadyAsync();

        var response = await _client.GetAsync(GetAbsoluteUrl("/sitemap.xml"));
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync();
        var xml = XDocument.Parse(content);
        XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";

        var locElements = xml.Descendants(ns + "loc").ToList();
        if (locElements.Count == 0)
        {
            locElements = xml.Descendants("loc").ToList();
        }

        _sitemapPaths = locElements
            .Select(loc => Uri.TryCreate(loc.Value.Trim(), UriKind.Absolute, out var uri)
                ? uri.PathAndQuery
                : string.Empty)
            .Select(path => string.IsNullOrEmpty(path) ? "/" : path)
            .Where(path => !string.IsNullOrEmpty(path))
            .Distinct()
            .ToList();
    }

    [OneTimeTearDown]
    public void StopApplication()
    {
        _client.Dispose();

        _mailDirectory.Delete();

        if (_appProcess is not null && !_appProcess.HasExited)
        {
            _appProcess.Kill(entireProcessTree: true);
        }

        _appProcess?.Dispose();
    }

    [Test]
    public async Task GetSitemapEndpoints_ReturnSuccessAndCorrectContentType()
    {
        foreach (var path in _sitemapPaths)
        {
            var response = await GotoOkAsync(GetAbsoluteUrl(path).ToString(), WaitUntilState.DOMContentLoaded);

            response.Headers["content-type"].Should().StartWith("text/html", $"{path} should return HTML");
        }
    }

    [Test]
    public async Task SubmitContactForm_WithValidData()
    {
        _mailDirectory.Clear();

        var contactPath = _sitemapPaths.FirstOrDefault(path =>
            path.Contains("kontakt", StringComparison.OrdinalIgnoreCase)) ?? "/kontakt";

        await GotoOkAsync(GetAbsoluteUrl(contactPath).ToString(), WaitUntilState.DOMContentLoaded);

        var captchaResult = await SolveCaptchaAsync();

        await Page.Locator("#Email").FillAsync("playwright@example.com");
        await Page.Locator("#Gender").SelectOptionAsync("m");
        await Page.Locator("#FirstName").FillAsync("Playwright");
        await Page.Locator("#LastName").FillAsync("Test");
        await Page.Locator("#PhoneNumber").FillAsync("0123456789");
        await Page.Locator("#Subject").FillAsync("Playwright Contact Form Test");
        await Page.Locator("#Message").FillAsync("Automated test of the contact form.");
        await Page.Locator("#Captcha").FillAsync(captchaResult.ToString());

        await SubmitFormAndWaitForUrlAsync("**/kontakt:nachricht-erhalten");

        Page.Url.Should().Contain("/kontakt:nachricht-erhalten");

        var mail = await _mailDirectory.WaitForMessageAsync(TimeSpan.FromSeconds(10));

        AssertFormMail(mail, "Playwright Contact Form Test", "playwright@example.com",
            "Automated test of the contact form.", "Playwright Test", "E-Mail:  playwright@example.com");
    }

    [Test]
    public async Task SubmitTrialTrainingForm_WithValidData()
    {
        _mailDirectory.Clear();

        var trialTrainingPath = _sitemapPaths.FirstOrDefault(path =>
            path.Equals("/training/ausprobieren", StringComparison.OrdinalIgnoreCase));

        trialTrainingPath.Should().Be("/training/ausprobieren",
            "the sitemap should contain the trial-training form page. Available paths: {0}",
            string.Join(", ", _sitemapPaths));

        await GotoOkAsync(GetAbsoluteUrl(trialTrainingPath!).ToString(), WaitUntilState.DOMContentLoaded);

        var captchaResult = await SolveCaptchaAsync();

        await Page.Locator("#Gender").SelectOptionAsync("m");
        await Page.Locator("#FirstName").FillAsync("Playwright");
        await Page.Locator("#LastName").FillAsync("Trial");
        await Page.Locator("#Email").FillAsync("playwright-trial@example.com");
        await Page.Locator("#PhoneNumber").FillAsync("0123456789");
        await Page.Locator("#Age").FillAsync("25");
        await Page.Locator("#Experience").SelectOptionAsync("hobby");
        await Page.Locator("#TeamPreference").SelectOptionAsync("mixed");
        await Page.Locator("#Goal").SelectOptionAsync("active");
        await Page.Locator("#Comment").FillAsync("Automated Playwright trial-training request.");
        await Page.Locator("#Captcha").FillAsync(captchaResult.ToString());

        await SubmitFormAndWaitForUrlAsync("**/probetraining:anfrage-erhalten");

        Page.Url.Should().Contain("/probetraining:anfrage-erhalten");

        var mail = await _mailDirectory.WaitForMessageAsync(TimeSpan.FromSeconds(10));

        AssertFormMail(mail, "Anfrage: Probetraining", "playwright-trial@example.com",
            "Automated Playwright trial-training request.", "Alter: 25", "E-Mail:  playwright-trial@example.com");
    }

    #region *** Helper Methods

    private async Task WaitUntilReadyAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));

        while (!timeout.IsCancellationRequested)
        {
            if (_appProcess?.HasExited == true)
            {
                throw new InvalidOperationException(
                    $"The ClubSite application stopped before startup completed (exit code {_appProcess.ExitCode}).");
            }

            try
            {
                using var response = await _client.GetAsync(GetAbsoluteUrl("/sitemap.xml"), timeout.Token);
                if (response.IsSuccessStatusCode)
                {
                    return;
                }
            }
            catch (HttpRequestException) when (!timeout.IsCancellationRequested)
            {
            }

            await Task.Delay(500, timeout.Token);
        }

        throw new TimeoutException("The ClubSite application did not become ready within 60 seconds.");
    }

    #endregion
}

