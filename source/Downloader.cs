using System;
using System.Collections.Generic;

namespace Spludlow.MameAO
{

	public class Downloader
	{
		private static string NoneError = "No Download Method selected. Please select on settings page.";

		public static FileDetail MachineRom(string core, string machine)
		{
			switch (Globals.Settings.Options["Download"])
			{
				case "None":
					throw new ApplicationException(NoneError);

				case "ArchiveOrg":
					ArchiveOrgItem item = Globals.ArchiveOrgItems[ItemType.MachineRom][0];
					ArchiveOrgFile file = item.GetFile(machine);
					return file == null ? null : new FileDetail(item.DownloadLink(file), file.size);

				case "DomeBt":
					return BitTorrent.MachineRom(core, machine);

				case "QBitTorrent":
					string type = "mr";
					switch (core)
					{
						case "pinmame":
							type = "pinmame";
							break;
					}
					return QBitTorrent.Download(core, type, $"{machine}.zip");

				default:
					throw new ApplicationException("Bad Download Method");
			}
		}

		public static FileDetail MachineDisk(string core, string machine, string disk)
		{
			switch (Globals.Settings.Options["Download"])
			{
				case "None":
					throw new ApplicationException(NoneError);

				case "ArchiveOrg":
					ArchiveOrgItem item = Globals.ArchiveOrgItems[ItemType.MachineDisk][0];
					ArchiveOrgFile file = item.GetFile($"{machine}/{disk}");
					return file == null ? null : new FileDetail(item.DownloadLink(file), file.size);

				case "DomeBt":
					return BitTorrent.MachineDisk(core, machine, disk);

				case "QBitTorrent":
					return QBitTorrent.Download(core, "md", $"{machine}\\{disk}.chd");

				default:
					throw new ApplicationException("Bad Download Method");
			}
		}

		public static FileDetail SoftwareRom(string core, string list, string software)
		{
			switch (Globals.Settings.Options["Download"])
			{
				case "None":
					throw new ApplicationException(NoneError);

				case "ArchiveOrg":
					ArchiveOrgItem item = Globals.ArchiveOrgItems[ItemType.SoftwareRom][0];
					ArchiveOrgFile file = item.GetFile(list);
					if (file == null)
						return null;

					Dictionary<string, long> softwareSizes = item.GetZipContentsSizes(file, list.Length + 1, 4) ?? throw new ApplicationException($"Can't get software sizes for Software ROM in list: {list}");

					string url = $"{item.DownloadLink(file)}/{Uri.EscapeDataString(list)}%2f{Uri.EscapeDataString(software)}.zip";

					return softwareSizes.ContainsKey(software) == false ? null : new FileDetail(url, softwareSizes[software]);

				case "DomeBt":
					return BitTorrent.SoftwareRom(core, list, software);

				case "QBitTorrent":
					string type = "sr";
					switch (core)
					{
						case "fbneo":
							type = "fbneo";
							break;

						case "pinball-visual":
							core = "pinball";
							type = "visual";
							break;

					}
					return QBitTorrent.Download(core, type, $"{list}\\{software}.zip");

				default:
					throw new ApplicationException("Bad Download Method");
			}
		}

		public static FileDetail SoftwareDisk(string core, string list, string software, string disk)
		{
			switch (Globals.Settings.Options["Download"])
			{
				case "None":
					throw new ApplicationException(NoneError);

				case "ArchiveOrg":
					ArchiveOrgItem[] items = ArchiveOrgItem.GetItems(ItemType.SoftwareDisk, list);
					foreach (ArchiveOrgItem item in items)
					{
						string key = $"{list}/{software}/{disk}";

						if (item.Tag != null && item.Tag != "*")
							key = $"{software}/{disk}";

						ArchiveOrgFile file = item.GetFile(key);
						if (file != null)
							return new FileDetail(item.DownloadLink(file), file.size);
					}
					return null;

				case "DomeBt":
					return BitTorrent.SoftwareDisk(core, list, software, disk);

				case "QBitTorrent":
					string type = "sd";
					switch (core)
					{
						case "fbneo":
							type = "fbneo";
							break;
					}
					return QBitTorrent.Download(core, type, $"{list}\\{software}\\{disk}.chd");

				default:
					throw new ApplicationException("Bad Download Method");
			}
		}

	}
}
