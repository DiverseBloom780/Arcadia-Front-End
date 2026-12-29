using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Arcadia.Core.Models;

namespace Arcadia.SmartWizard;

/// <summary>Reads TeknoParrot profiles without changing them.</summary>
public sealed class TeknoParrotDiagnosticProvider : IDiagnosticProvider
{
    public string Id => "teknoparrot";

    public IEnumerable<DiagnosticResult> Diagnose(DiagnosticContext context)
    {
        foreach (var game in context.Games.Where(game => game.LaunchType == LaunchType.TeknoParrot))
        {
            if (string.IsNullOrWhiteSpace(game.TeknoParrotProfilePath) || !File.Exists(game.TeknoParrotProfilePath))
            {
                yield return Result("teknoparrot.profile-missing", game, DiagnosticSeverity.Error,
                    "The TeknoParrot profile is missing or unavailable.",
                    "Select an existing profile in the game's launch settings.");
                continue;
            }

            XDocument? document = null;
            DiagnosticResult? invalidProfile = null;
            try { document = XDocument.Load(game.TeknoParrotProfilePath); }
            catch (Exception ex)
            {
                invalidProfile = Result("teknoparrot.profile-invalid", game, DiagnosticSeverity.Error,
                    $"The TeknoParrot profile is not valid XML: {ex.Message}",
                    "Replace the profile with a valid file or regenerate it in TeknoParrot.");
            }
            if (invalidProfile != null)
            {
                yield return invalidProfile;
                continue;
            }

            var root = document!.Root;
            if (root == null)
            {
                yield return Result("teknoparrot.profile-invalid", game, DiagnosticSeverity.Error,
                    "The TeknoParrot profile is empty.", "Replace the profile with a valid file.");
                continue;
            }

            string? name = root.Descendants().FirstOrDefault(element => element.Name.LocalName == "GameName")?.Value;
            if (string.IsNullOrWhiteSpace(name))
                yield return Result("teknoparrot.game-name-missing", game, DiagnosticSeverity.Warning,
                    "The TeknoParrot profile has no GameName value.",
                    "Open the profile in TeknoParrot and save a complete profile.");

            foreach (var element in root.Descendants().Where(element =>
                         element.Name.LocalName is "GamePath" or "ExecutablePath"))
            {
                string value = element.Value.Trim();
                if (value.Length == 0) continue;
                if (!File.Exists(value) && !Directory.Exists(value))
                    yield return Result("teknoparrot.game-path-missing", game, DiagnosticSeverity.Error,
                        $"The profile references a missing path: {value}",
                        "Reconnect the storage device or correct the path in TeknoParrot.");
            }
        }
    }

    private DiagnosticResult Result(string id, Game game, DiagnosticSeverity severity, string explanation, string repair) =>
        new()
        {
            Id = id + ":" + game.Id,
            ProviderId = Id,
            Severity = severity,
            AffectedItem = game.Title,
            Explanation = explanation,
            ProposedRepair = repair,
            SupportsAutomaticRepair = false,
            GameId = game.Id
        };
}
