using System;
using System.Collections.Generic;

namespace Spludlow.MameAO
{
	public enum DownloadMethod
	{
		None,
		ArchiveOrg,
		DomeBt,
		QBitTorrent,
	}
	public class Downloader
	{
		public static DownloadMethod DownloadMethod = DownloadMethod.QBitTorrent;	//	TODO !!!!!!!!!!!!!!!!!!!!!

		public static FileDetail MachineRom(string core, string machine)
		{
			switch (DownloadMethod)
			{
				case DownloadMethod.None:
					throw new ApplicationException("No Download Method Enabled");

				case DownloadMethod.ArchiveOrg:
					ArchiveOrgItem item = Globals.ArchiveOrgItems[ItemType.MachineRom][0];
					ArchiveOrgFile file = item.GetFile(machine);
					return file == null ? null : new FileDetail(item.DownloadLink(file), file.size);

				case DownloadMethod.DomeBt:
					return BitTorrent.MachineRom(core, machine);

				case DownloadMethod.QBitTorrent:
					string type = "mr";
					switch (core)
					{
						case "pinmame":
							type = "pinmame";
							break;
					}
					return QBitTorrent.Download(core, type, $"{machine}.zip");

				default:
					throw new ApplicationException($"Download Method not supported: {DownloadMethod}");
			}
		}

		public static FileDetail MachineDisk(string core, string machine, string disk)
		{
			switch (DownloadMethod)
			{
				case DownloadMethod.None:
					throw new ApplicationException("No Download Method Enabled");

				case DownloadMethod.ArchiveOrg:
					ArchiveOrgItem item = Globals.ArchiveOrgItems[ItemType.MachineDisk][0];
					ArchiveOrgFile file = item.GetFile($"{machine}/{disk}");
					return file == null ? null : new FileDetail(item.DownloadLink(file), file.size);

				case DownloadMethod.DomeBt:
					return BitTorrent.MachineDisk(core, machine, disk);

				case DownloadMethod.QBitTorrent:
					return QBitTorrent.Download(core, "md", $"{machine}\\{disk}.chd");

				default:
					throw new ApplicationException($"Download Method not supported: {DownloadMethod}");
			}
		}

		public static FileDetail SoftwareRom(string core, string list, string software)
		{
			switch (DownloadMethod)
			{
				case DownloadMethod.None:
					throw new ApplicationException("No Download Method Enabled");

				case DownloadMethod.ArchiveOrg:
					ArchiveOrgItem item = Globals.ArchiveOrgItems[ItemType.SoftwareRom][0];
					ArchiveOrgFile file = item.GetFile(list);
					if (file == null)
						return null;

					Dictionary<string, long> softwareSizes = item.GetZipContentsSizes(file, list.Length + 1, 4) ?? throw new ApplicationException($"Can't get software sizes for Software ROM in list: {list}");

					string url = $"{item.DownloadLink(file)}/{Uri.EscapeDataString(list)}%2f{Uri.EscapeDataString(software)}.zip";

					return softwareSizes.ContainsKey(software) == false ? null : new FileDetail(url, softwareSizes[software]);

				case DownloadMethod.DomeBt:
					return BitTorrent.SoftwareRom(core, list, software);

				case DownloadMethod.QBitTorrent:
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
					throw new ApplicationException($"Download Method not supported: {DownloadMethod}");
			}
		}

		public static FileDetail SoftwareDisk(string core, string list, string software, string disk)
		{
			switch (DownloadMethod)
			{
				case DownloadMethod.None:
					throw new ApplicationException("No Download Method Enabled");

				case DownloadMethod.ArchiveOrg:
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

				case DownloadMethod.DomeBt:
					return BitTorrent.SoftwareDisk(core, list, software, disk);

				case DownloadMethod.QBitTorrent:
					string type = "sd";
					switch (core)
					{
						case "fbneo":
							type = "fbneo";
							break;
					}
					return QBitTorrent.Download(core, type, $"{list}\\{software}\\{disk}.chd");

				default:
					throw new ApplicationException($"Download Method not supported: {DownloadMethod}");
			}
		}

	}
}
