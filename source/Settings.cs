using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Spludlow.MameAO
{
	public class Settings
	{
		private readonly string Filename;

		public Dictionary<string, List<string>> AvailableOptions = new Dictionary<string, List<string>>()
		{
			{ "Download", new List<string>(new string[] { "None", "ArchiveOrg", "DomeBt", "QBitTorrent" }) },
			{ "Artwork", new List<string>(new string[] { "No", "Artworks", "ArtworksAlt", "ArtworksWideScreen" }) },
			{ "Cheats", new List<string>(new string[] { "No", "Yes" }) },
			{ "PlaceReport", new List<string>(new string[] { "No", "Yes" }) },
			{ "Window", new List<string>(new string[] { "No", "Yes" }) },
			{ "PinballAllVersions", new List<string>(new string[] { "No", "Yes" }) },
			{ "PhoneHome", new List<string>(new string[] { "Yes", "YesVerbose", "No" }) },
			{ "SnapHome", new List<string>(new string[] { "No", "Yes" }) },
			{ "SnapNative", new List<string>(new string[] { "Yes", "No" }) },
		};

		public Dictionary<string, string> OptionDescriptions = new Dictionary<string, string>() {
			{ "Download", "Download Method. See the <a href=\"https://github.com/sam-ludlow/mame-ao#download-method\" target=\"_blank\">README</a> for more details." },
			{ "Artwork", "Place Artwork Files. Note when set to \"No\" the machine artwork directories will be deleted. If changing artwork types run the machne with \"No\" first." },
			{ "Cheats", "Use Pugsy's Cheats." },
			{ "PlaceReport", "Report on placing files (rom, disk, samples, artwork)." },
			{ "Window", "Run MAME in a windows, use \"No\" for normal full screen." },
			{ "PinballAllVersions", "Make all table versions available, or latest version 10 only (change core to enable)." },
			{ "PhoneHome", "Help the project by submitting usage data. Switch to \"No\" if you do not want. To see exaclty what's being sent switch to \"YesVerbose\". See the <a href=\"https://github.com/sam-ludlow/mame-ao#phone-home\" target=\"_blank\">README</a>." },
			{ "SnapHome", "Submit F12 snaps to the mother ship. PhoneHome must be enabled. See the <a href=\"https://github.com/sam-ludlow/mame-ao#snap-home\" target=\"_blank\">README</a>." },
			{ "SnapNative", "F12 snaps will not have overlays. You normally want this \"Yes\", but sometimes set to \"No\" for example multi-screen machines." },
		};

		public Dictionary<string, string> Options = new Dictionary<string, string>();

		public Settings()
		{
			Filename = Path.Combine(Globals.RootDirectory, "_Settings.txt");

			Options = ReadDictionary();

			WriteDictionary();
		}

		public void Set(string key, string value)
		{
			if (AvailableOptions.ContainsKey(key) == false || AvailableOptions[key].Contains(value) == false)
				throw new ApplicationException($"Bad setting key:{key} value:{value}");

			Options[key] = value;

			WriteDictionary();
		}

		private Dictionary<string, string> ReadDictionary()
		{
			Dictionary<string, string> result = new Dictionary<string, string>();

			if (File.Exists(Filename) == true)
			{
				using (StreamReader reader = new StreamReader(Filename, Encoding.UTF8))
				{
					string line;
					while ((line = reader.ReadLine()) != null)
					{
						string[] parts = line.Split('\t');
						if (parts.Length != 2)
							continue;

						string key = parts[0];
						string value = parts[1];

						if (AvailableOptions.ContainsKey(key) == false)
							continue;

						if (AvailableOptions[key].Contains(value) == false)
							continue;

						result.Add(key, value);
					}
				}
			}

			foreach (string key in AvailableOptions.Keys)
			{
				if (result.ContainsKey(key) == false)
					result.Add(key, AvailableOptions[key][0]);
			}

			return result;
		}

		private void WriteDictionary()
		{
			StringBuilder result = new StringBuilder();
			foreach (string key in Options.Keys)
				result.AppendLine($"{key}\t{Options[key]}");
			File.WriteAllText(Filename, result.ToString(), Encoding.UTF8);
		}
	}
}
