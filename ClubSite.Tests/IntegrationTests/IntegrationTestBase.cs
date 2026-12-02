// Copyright (C) axuno gGmbH and Contributors.
// This software may be modified and distributed under the terms
// of the MIT license. See the LICENSE file for details.
// https://github.com/axuno/ClubSite

using System.Net;
using System.Xml.Linq;
using FluentAssertions;
using Microsoft.Playwright;
using Microsoft.Playwright.NUnit;
using MimeKit;

namespace ClubSite.Tests.IntegrationTests;

/// <summary>
/// Base class for Playwright integration tests with shared navigation, form and captcha helpers.
/// Derived fixtures set <see cref="BaseUrl"/> once the application under test is listening.
/// </summary>
public abstract class IntegrationTestBase : PageTest
{
    private const string FetchTextScript =
        "async src => { const response = await fetch(src); if (!response.ok) throw new Error(response.status); return await response.text(); }";

    protected string BaseUrl { get; set; } = string.Empty;

    protected Uri GetAbsoluteUrl(string url) => new(new Uri(BaseUrl), url);

    protected async Task<IResponse> GotoOkAsync(string url, WaitUntilState waitUntil = WaitUntilState.Load)
    {
        var response = await Page.GotoAsync(url, new PageGotoOptions { WaitUntil = waitUntil });

        response.Should().NotBeNull($"{url} should return a page response");
        response!.Status.Should().Be((int)HttpStatusCode.OK, $"{url} should return HTTP 200");

        return response;
    }

    protected async Task SubmitFormAndWaitForUrlAsync(string urlPattern)
    {
        var navigationTask = Page.WaitForURLAsync(urlPattern, new PageWaitForURLOptions { Timeout = 30_000 });

        await Page.Locator("button[type='submit']").ClickAsync();
        await navigationTask;
    }

    /// <summary>
    /// Reads the captcha image of the current page and returns the answer to its arithmetic expression.
    /// </summary>
    protected async Task<int> SolveCaptchaAsync()
    {
        var captchaImage = Page.Locator("#CaptchaImage");
        await captchaImage.WaitForAsync();

        var captchaSource = await captchaImage.GetAttributeAsync("src");
        captchaSource.Should().NotBeNullOrEmpty();

        var captchaSvg = await Page.EvaluateAsync<string>(FetchTextScript, GetAbsoluteUrl(captchaSource!).ToString());
        var captchaText = XDocument.Parse(captchaSvg).Descendants()
            .First(element => element.Name.LocalName == "text")
            .Value;

        return IntegrationTestHelpers.CalculateCaptchaResult(captchaText);
    }

    protected static void AssertFormMail(MimeMessage mail, string subject, string replyToAddress, params string[] bodyFragments)
    {
        mail.Subject.Should().Be(subject);
        mail.From.Mailboxes.Should().ContainSingle(mailbox => mailbox.Address == "noreply@volleyballclub.de");
        mail.ReplyTo.Mailboxes.Should().ContainSingle(mailbox => mailbox.Address == replyToAddress);

        foreach (var fragment in bodyFragments)
        {
            mail.TextBody.Should().Contain(fragment);
        }
    }
}
