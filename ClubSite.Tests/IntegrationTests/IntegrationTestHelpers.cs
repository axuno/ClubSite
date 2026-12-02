// Copyright (C) axuno gGmbH and Contributors.
// This software may be modified and distributed under the terms
// of the MIT license. See the LICENSE file for details.
// https://github.com/axuno/ClubSite

using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using FluentAssertions;

namespace ClubSite.Tests.IntegrationTests;

internal static class IntegrationTestHelpers
{
    public static string FindSolutionDirectory()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "ClubSite.slnx")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate ClubSite.slnx.");
    }

    /// <summary>
    /// Returns a port that is free at the time of the call. The listener is released before the caller
    /// binds the port, so another process could in theory take it in between.
    /// </summary>
    public static int GetFreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    public static int CalculateCaptchaResult(string expression)
    {
        var match = Regex.Match(
            expression.Trim(),
            @"^(\d+)\s*([+*\-/–])\s*(\d+)$");

        match.Success.Should().BeTrue($"captcha expression '{expression}' should be supported");

        var firstNumber = int.Parse(match.Groups[1].Value);
        var operatorCharacter = match.Groups[2].Value;
        var secondNumber = int.Parse(match.Groups[3].Value);

        return operatorCharacter switch
        {
            "+" => firstNumber + secondNumber,
            "-" or "–" => firstNumber - secondNumber,
            "*" => firstNumber * secondNumber,
            "/" => firstNumber / secondNumber,
            _ => throw new InvalidOperationException($"Unsupported captcha operator: {operatorCharacter}")
        };
    }
}
