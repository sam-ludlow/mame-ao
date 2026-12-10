using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Web;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Spludlow.MameAO
{
	public class FileDetail
	{
		public string Filename;
		public long Length;

		public FileDetail(string filename, long length)
		{
			Filename = filename;
			Length = length;
		}
	}

	public class BitTorrent
	{
		public static string ClientUrl = "http://localhost:12381";

		public static TimeSpan RestartLimit = TimeSpan.FromMinutes(5);

		public static dynamic DomeInfo()
		{
			try
			{
				string info = Tools.Query($"{ClientUrl}/api/info");
				return JsonConvert.DeserializeObject<dynamic>(info);
			}
			catch (TaskCanceledException)
			{
				return null;
			}
			catch (HttpRequestException)
			{
				return null;
			}
		}

		public static bool IsInstalled()
		{
			string exeFilename = Path.Combine(Globals.BitTorrentDirectory, "dome-bt.exe");

			return File.Exists(exeFilename);
		}

		public static void Remove()
		{
			dynamic info = DomeInfo();

			if (info != null)
			{
				int pid = (int)info.pid;

				Console.Write("Killing DOME-BT...");
				using (Process startingProcess = Process.GetProcessById(pid))
				{
					startingProcess.Kill();
					startingProcess.WaitForExit();
				}
				Console.WriteLine("...done");
			}

			Console.Write("Removing DOME-BT...");
			try
			{
				DeleteBitTorrentDirectory(Globals.BitTorrentDirectory);
			}
			catch (UnauthorizedAccessException e)
			{
				throw new ApplicationException("Looks like DOME-BT is currently running, please kill all DOME-BT processes and try again, " + e.Message, e);
			}

			Directory.CreateDirectory(Globals.BitTorrentDirectory);
			Console.WriteLine("...done");

			Globals.BitTorrentAvailable = false;
		}

		public static void Initialize()
		{
			Tools.ConsoleHeading(2, "DOME-BT Bit Torrents");

			GitHubRepo repo = Globals.GitHubRepos["dome-bt"];

			string zipName = $"dome-bt-{repo.tag_name}.zip";

			string exeFilename = Path.Combine(Globals.BitTorrentDirectory, "dome-bt.exe");

			string remoteVersion = repo.tag_name;

			string localVersion = null;
			if (File.Exists(exeFilename) == true)
			{
				Version version = AssemblyName.GetAssemblyName(exeFilename).Version;
				localVersion = $"{version.Major}.{version.Minor}";

				Console.WriteLine($"DOME-BT Installed version:	{localVersion}");
			}

			dynamic info = DomeInfo();

			if (info != null && (string)info.version == remoteVersion)
			{
				Console.WriteLine($"DOME-BT Already running {info.version}");
			}
			else
			{
				if (info != null)
				{
					int pid = (int)info.pid;

					Console.Write("Killing DOME-BT...");
					using (Process startingProcess = Process.GetProcessById(pid))
					{
						startingProcess.Kill();
						startingProcess.WaitForExit();
					}
					Console.WriteLine("...done");
				}

				if (localVersion == null || localVersion != remoteVersion)
				{
					Console.Write("Installing DOME-BT...");

					try
					{
						DeleteBitTorrentDirectory(Globals.BitTorrentDirectory);
					}
					catch (UnauthorizedAccessException e)
					{
						throw new ApplicationException("Looks like DOME-BT is currently running, please kill all DOME-BT processes and try again, " + e.Message, e);
					}

					Directory.CreateDirectory(Globals.BitTorrentDirectory);

					string zipFilename = Path.Combine(Globals.BitTorrentDirectory, zipName);

					Tools.Download(repo.Assets[zipName], zipFilename);

					ZipFile.ExtractToDirectory(zipFilename, Globals.BitTorrentDirectory);
					Console.WriteLine("...done");
				}

				Start();
			}

			Globals.BitTorrentAvailable = true;
		}

		public static void DeleteBitTorrentDirectory(string directory)
		{
			if (Directory.Exists(directory) == false)
				return;

			List<string> keepFilenames = new List<string>(new string[] { "_config.txt" });

			foreach (string filename in Directory.GetFiles(directory))
			{
				if (keepFilenames.Contains(Path.GetFileName(filename)) == true)
					continue;

				File.Delete(filename);
			}

			foreach (string subDirectory in Directory.GetDirectories(directory))
				Directory.Delete(subDirectory, true);
		}

		public static void Restart()
		{
			Stop();
			Start();
			WaitReady();
		}

		public static void WaitReady()
		{
			dynamic info = DomeInfo();
			if (info?.ready_seconds != null)
				return;

			Console.Write("Waiting for DOME-BT to be ready ...");

			for (int retry = 0; retry < 12; ++retry)
			{
				info = DomeInfo();
				if (info != null)
					break;

				Console.Write("o");
				Thread.Sleep(2000);
			}

			if (info == null)
				throw new ApplicationException("Failed to connect to DOME-BT");

			while (true)
			{
				info = DomeInfo() ?? throw new ApplicationException("Lost connection to DOME-BT");

				if (info.ready_seconds != null)
					break;

				Console.Write(".");
				Thread.Sleep(4000);
			}

			Console.WriteLine("...done");
		}

		public static void Start()
		{
			string exeFilename = Path.Combine(Globals.BitTorrentDirectory, "dome-bt.exe");

			Console.Write("Starting DOME-BT...");
			ProcessStartInfo startInfo = new ProcessStartInfo(exeFilename)
			{
				WorkingDirectory = Globals.BitTorrentDirectory,
				UseShellExecute = true,
			};
			using (Process process = new Process())
			{
				process.StartInfo = startInfo;
				process.Start();

				if (process.HasExited == true)
					throw new ApplicationException($"DOME-BT exited imediatly after starting {process.ExitCode}.");
			}
			Console.WriteLine("...done");
		}

		public static void Stop()
		{
			dynamic info = DomeInfo();

			if (info != null)
			{
				Console.WriteLine("Asking DOME-BT to stop");
				Tools.Query($"{ClientUrl}/api/stop");

				int pid = (int)info.pid;

				Console.Write("Waiting for DOME-BT to stop ...");
				using (Process startingProcess = Process.GetProcessById(pid))
				{
					startingProcess.WaitForExit();
				}
				Console.WriteLine("...done");
			}
		}

		public static void StopTorrent(string hash)
		{
			dynamic info = DomeInfo();

			if (info != null)
			{
				Console.Write("Stopping Torrent...");
				Tools.Query($"{ClientUrl}/api/stop_torrent?hash={hash}");

				WaitTorrentState(hash, new string[] { "Stopped" });

				Console.WriteLine("...done");
			}
		}

		public static void StartTorrent(string hash)
		{
			dynamic info = DomeInfo();

			if (info != null)
			{
				Console.Write("Starting Torrent...");
				Tools.Query($"{ClientUrl}/api/start_torrent?hash={hash}");

				WaitTorrentState(hash, new string[] { "Downloading", "Seeding" });

				Console.WriteLine("...done");
			}
		}
		public static void WaitTorrentState(string hash, string[] states)
		{
			var statesSet = new HashSet<string>(states);

			string state = null;
			while (statesSet.Contains(state) == false)
			{
				if (state != null)
					Thread.Sleep(1000);

				dynamic info = DomeInfo();

				var torrent = ((JArray)info.torrents).SingleOrDefault(t => (string)t["hash"] == hash);

				state = torrent != null ? (string)torrent["state"] : "";

				Console.Write(".");
			}
		}

		public static void ReloadTorrent(string hash)
		{
			dynamic info = DomeInfo();

			if (info != null)
			{
				Console.Write("Reloading Torrent...");
				Tools.Query($"{ClientUrl}/api/reload_torrent?hash={hash}");

				WaitTorrentState(hash, new string[] { "Stopped" });

				Console.WriteLine("...done");
			}
		}


		public static void EnableCore(string coreName)
		{
			EnableCore(new string[] { coreName });
		}

		public static void EnableCore(string[] coreNames)
		{
			dynamic info = JsonConvert.DeserializeObject<dynamic>(Tools.Query($"{ClientUrl}/api/info"));

			List<string> cores = ((JArray)info.cores).ToObject<List<string>>();

			var required = coreNames.Where(name => !cores.Contains(name)).ToList();

			if (required.Count == 0)
				return;

			cores.AddRange(required);

			string configFilename = Path.Combine(Globals.BitTorrentDirectory, "_config.txt");
			var configs = Tools.LoadDictionary(configFilename);

			configs["cores"] = String.Join(", ", cores);
			
			Tools.SaveDictionary(configFilename, configs);

			Tools.ConsoleHeading(2, new string[] { "Restarting BOME-BT to enable core, configuration updated.", configFilename, String.Join(", ", coreNames) + " => " + String.Join(", ", cores) });

			Restart();
		}

		public static readonly Dictionary<string, ItemType> ShortNameItemTypeLookup = new Dictionary<string, ItemType>()
		{
			{ "mr", ItemType.MachineRom },
			{ "md", ItemType.MachineDisk },
			{ "sr", ItemType.SoftwareRom },
			{ "sd", ItemType.SoftwareDisk },
		};

		public static Dictionary<ItemType, string> TorrentHashes(string coreName)
		{
			Dictionary<ItemType, string> result = new Dictionary<ItemType, string>();

			dynamic info = JsonConvert.DeserializeObject<dynamic>(Tools.Query($"{ClientUrl}/api/info"));

			foreach (dynamic torrent in info.torrents)
			{
				if (coreName != (string)torrent.core)
					continue;

				ItemType type = ShortNameItemTypeLookup[(string)torrent.type];
				result.Add(type, (string)torrent.hash);
			}
			
			return result;
		}

		public static JArray Files(string hash)
		{
			return JsonConvert.DeserializeObject<dynamic>(Tools.Query($"{ClientUrl}/api/files?hash={hash}"));
		}

		public static FileDetail MachineRom(string core, string machine)
		{
			return Download($"{ClientUrl}/api/file?core={core}&machine={HttpUtility.UrlEncode(machine)}");
		}

		public static FileDetail MachineDisk(string core, string machine, string disk)
		{
			return Download($"{ClientUrl}/api/file?core={core}&machine={HttpUtility.UrlEncode(machine)}&disk={HttpUtility.UrlEncode(disk)}");
		}

		public static FileDetail SoftwareRom(string core, string list, string software)
		{
			return Download($"{ClientUrl}/api/file?core={core}&list={HttpUtility.UrlEncode(list)}&software={HttpUtility.UrlEncode(software)}");
		}

		public static FileDetail SoftwareDisk(string core, string list, string software, string disk)
		{
			return Download($"{ClientUrl}/api/file?core={core}&list={HttpUtility.UrlEncode(list)}&software={HttpUtility.UrlEncode(software)}&disk={HttpUtility.UrlEncode(disk)}");
		}

		public static FileDetail Download(string apiUrl)
		{
			Initialize();
			WaitReady();

			if (Globals.Core.Name == "pinball-visual")
				EnableCore(new string[] { "pinball", "pinmame" });
			else
				EnableCore(Globals.Core.Name);

			long expectedSize = -1;

			float percent_complete_previous = -1.0f;

			DateTime changeTime = DateTime.Now;

			int restartAttempt = 1;

			while (true)
			{
				dynamic fileInfo;

				try
				{
					fileInfo = JsonConvert.DeserializeObject<dynamic>(Tools.Query(apiUrl));
				}
				catch (HttpRequestException e)
				{
					if (e.Message.Contains("404") == true)
						return null;
					else
						throw e;
				}

				if (expectedSize == -1)
				{
					expectedSize = (long)fileInfo.length;
					lock (Globals.WorkerTaskInfo)
						Globals.WorkerTaskInfo.BytesTotal = expectedSize;
				}

				float percent_complete = (float)fileInfo.percent_complete;

				lock (Globals.WorkerTaskInfo)
					Globals.WorkerTaskInfo.BytesCurrent = (long)(expectedSize / 100.0 * (long)percent_complete);

				TimeSpan waitSpan = DateTime.Now - changeTime;

				Console.WriteLine($"Torrent:\t{DateTime.Now}\t{(long)fileInfo.length}\t{percent_complete}\t{Math.Round(waitSpan.TotalSeconds, 0)}/{RestartLimit.TotalSeconds}\t{apiUrl}");

				if (percent_complete == 100.0f)
					return new FileDetail((string)fileInfo.filename, (long)fileInfo.length);

				if (percent_complete == percent_complete_previous)
				{
					if (waitSpan > RestartLimit)
					{
						string hash = (string)fileInfo.torrent_hash;

						Tools.ConsoleHeading(2, new string[] {
							$"DOME-BT is not downloading. Restarting attempt: {restartAttempt}",
							hash
						});

						switch (restartAttempt++)
						{
							case 1:
								StopTorrent(hash);
								StartTorrent(hash);
								break;

							case 2:
								StopTorrent(hash);
								ReloadTorrent(hash);
								StartTorrent(hash);
								break;

							default:
								Restart();
								break;
						}

						changeTime = DateTime.Now;
					}
				}
				else
				{
					changeTime = DateTime.Now;
				}
				percent_complete_previous = percent_complete;

				Thread.Sleep(5000);
			}
		}
	}
}
