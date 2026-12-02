// Copyright (C) axuno gGmbH and Contributors.
// This software may be modified and distributed under the terms
// of the MIT license. See the LICENSE file for details.
// https://github.com/axuno/ClubSite

using MimeKit;

namespace ClubSite.Tests.IntegrationTests;

/// <summary>
/// Directory into which the application writes outgoing mails as .eml files (file-based mail sender).
/// </summary>
public sealed class MailDirectory
{
    public string DirectoryPath { get; } = Path.Combine(Path.GetTempPath(), "ClubSite.Playwright.Tests", Guid.NewGuid().ToString("N"));

    public void Clear()
    {
        Directory.CreateDirectory(DirectoryPath);

        foreach (var file in Directory.GetFiles(DirectoryPath, "*.eml"))
            File.Delete(file);
    }

    public void Delete()
    {
        if (Directory.Exists(DirectoryPath))
            Directory.Delete(DirectoryPath, recursive: true);
    }

    public async Task<MimeMessage> WaitForMessageAsync(TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;

        while (DateTime.UtcNow < deadline)
        {
            var mailFile = Directory.Exists(DirectoryPath)
                ? Directory.GetFiles(DirectoryPath, "*.eml")
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .FirstOrDefault()
                : null;

            if (mailFile is not null)
                return await MimeMessage.LoadAsync(mailFile);

            await Task.Delay(100);
        }

        throw new TimeoutException(
            $"The mail was not created in {DirectoryPath} within {timeout.TotalSeconds:0} seconds.");
    }
}
