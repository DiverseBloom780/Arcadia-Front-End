using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Arcadia.Core.Models;

namespace Arcadia.Launchers
{
    public class TeknoParrotIntegration
    {
        private string? _teknoParrotPath;
        private string? _userProfilesPath;
        private readonly string? _configuredPath;
        private readonly string? _configuredProfilesPath;

        public TeknoParrotIntegration(string? installationPath = null, string? profilesPath = null)
        {
            _configuredPath = installationPath;
            _configuredProfilesPath = profilesPath;
            DetectTeknoParrot();
        }

        private void DetectTeknoParrot()
        {
            try
            {
                var searchPaths = new List<string>();
                if (!string.IsNullOrWhiteSpace(_configuredPath)) searchPaths.Add(_configuredPath);
                searchPaths.AddRange(new[]
                {
                    @"C:\TeknoParrot",
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "TeknoParrot"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "TeknoParrot")
                });

                foreach (var path in searchPaths.Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    _teknoParrotPath = path;
                    if (!string.IsNullOrWhiteSpace(_configuredProfilesPath) && Directory.Exists(_configuredProfilesPath))
                    {
                        _userProfilesPath = _configuredProfilesPath;
                    }
                    else
                    {
                        var userProfiles = Path.Combine(path, "UserProfiles");
                        var gameProfiles = Path.Combine(path, "GameProfiles");
                        _userProfilesPath = Directory.Exists(userProfiles) ? userProfiles :
                            Directory.Exists(gameProfiles) ? gameProfiles : userProfiles;
                    }
                    break;
                }
            }
            catch { }
        }

        public List<Game> DetectInstalledGames()
        {
            var games = new List<Game>();
            if (string.IsNullOrEmpty(_userProfilesPath) || !Directory.Exists(_userProfilesPath))
                return games;

            try
            {
                var xmlFiles = Directory.GetFiles(_userProfilesPath, "*.xml");
                foreach (var xmlFile in xmlFiles)
                {
                    var game = ParseTeknoProfile(xmlFile);
                    if (game != null)
                    {
                        games.Add(game);
                    }
                }
            }
            catch (Exception ex)
            {
                throw new InvalidOperationException("TeknoParrot profile scan failed.", ex);
            }

            return games;
        }

        private Game? ParseTeknoProfile(string xmlPath)
        {
            try
            {
                var doc = XDocument.Load(xmlPath);
                var root = doc.Root;
                if (root == null) return null;

                string? gameName = root.Descendants().FirstOrDefault(element => element.Name.LocalName == "GameName")?.Value;
                if (string.IsNullOrEmpty(gameName)) return null;
                string? gamePath = root.Descendants().FirstOrDefault(element => element.Name.LocalName == "GamePath")?.Value?.Trim();

                return new Game
                {
                    Id = $"tp_{Path.GetFileNameWithoutExtension(xmlPath)}",
                    Title = gameName,
                    Platform = "Arcade",
                    LaunchType = LaunchType.TeknoParrot,
                    IsTeknoParrotGame = true,
                    TeknoParrotProfilePath = xmlPath,
                    RomPath = gamePath ?? string.Empty,
                    TeknoParrotType = DetectGameType(gameName)
                };
            }
            catch
            {
                return null;
            }
        }

        private TeknoParrotGameType DetectGameType(string title)
        {
            string t = title.ToLower();
            if (t.Contains("racing") || t.Contains("drift") || t.Contains("wangan") || t.Contains("initial d"))
                return TeknoParrotGameType.Racing;
            if (t.Contains("shooting") || t.Contains("gun") || t.Contains("house of the dead") || t.Contains("time crisis"))
                return TeknoParrotGameType.Shooting;
            if (t.Contains("fight") || t.Contains("street fighter") || t.Contains("tekken"))
                return TeknoParrotGameType.Fighting;
            
            return TeknoParrotGameType.Other;
        }
    }
}
