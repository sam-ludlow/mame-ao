using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Policy;
using System.Text;
using System.Threading.Tasks;
using System.Threading;


namespace Spludlow.MameAO
{
	public class QBitTorrent
	{
		public static string ClientUrl = "http://localhost:8080";

		public static void Test()
		{
			string magnetLink = "magnet:?xt=urn:btih:343fbafa66de33ed1480c8b250aacd65d29b519d&dn=PinMAME%203.6.0-1227%20ROMs%20%28split%29&tr=udp%3A%2F%2Ftracker.opentrackr.org%3A1337%2Fannounce&tr=udp%3A%2F%2Fexodus.desync.com%3A6969%2Fannounce";
			string myfile = "PinMAME 3.6.0-1227 ROMs (split)/america.zip";
			string directory = @"C:\Users\Sam\Downloads";

			if (Info() == null)
				throw new ApplicationException("cant connect to qbittorrent");

			string hash = AddTorrent(magnetLink);

			Console.WriteLine(hash);

			var files = GetFiles(hash);

			float percent = 0;

			while (percent != 100.0F)
			{
				percent = DownloadFile(hash, files[myfile]);

				Console.WriteLine($"percent:\t{percent}");

				if (percent != 100)
					Thread.Sleep(250);
			}

			string filename = Path.Combine(directory, myfile.Replace("/", "\\"));

			using (TempDirectory tempDir = new TempDirectory())
			{
				ZipFile.ExtractToDirectory(filename, tempDir.Path);
			}

		}

		public static dynamic Info()
		{
			try
			{
				string response = Tools.Query($"{ClientUrl}/api/v2/app/buildInfo");
				return JsonConvert.DeserializeObject<dynamic>(response);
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

		public static string AddTorrent(string magnetLink)
		{
			//
			// Add Torrent		!!! 409 if exists
			//
			Console.Write("Add torrent...");
			string response = Tools.QueryPost($"{ClientUrl}/api/v2/torrents/add", "application/x-www-form-urlencoded", $"urls={Uri.EscapeDataString(magnetLink)}");
			Console.WriteLine("done");
			dynamic result = JsonConvert.DeserializeObject<dynamic>(response);

			JArray added_torrent_ids = result.added_torrent_ids;

			if (added_torrent_ids == null || added_torrent_ids.Count == 0)
				throw new ApplicationException($"added_torrent_ids not found:\t{response}");

			string hash = added_torrent_ids[0].Value<string>();

			//
			// Wait for metadata
			//
			WaitForAnyState(hash, "metadata", new string[] { "downloading", "checkingDL", "stalledUP" });

			//
			// Stop Torrent
			//
			Console.Write("Stop torrent...");
			response = Tools.QueryPost($"{ClientUrl}/api/v2/torrents/stop", "application/x-www-form-urlencoded", $"hashes={hash}");
			result = JsonConvert.DeserializeObject<dynamic>(response);
			Console.WriteLine("done");

			//
			// Wait for stop
			//
			WaitForAnyState(hash, "stop", new string[] { "stoppedDL" });

			//
			// Get all file ids
			//
			Console.Write("Get files...");
			response = Tools.Query($"{ClientUrl}/api/v2/torrents/files?hash={hash}");
			Console.WriteLine("done");

			JArray files = JsonConvert.DeserializeObject<JArray>(response);
			var ids = files.Select(file => (int)file["index"]);

			//
			// Set all files to do not download
			//
			Console.Write("Do not download all...");
			Tools.QueryPost($"{ClientUrl}/api/v2/torrents/filePrio", "application/x-www-form-urlencoded", $"hash={hash}&id={String.Join("|", ids)}&priority=0");
			Console.WriteLine("done");

			//
			// Start Torrent
			//
			Console.Write("Start torrent...");
			Tools.QueryPost($"{ClientUrl}/api/v2/torrents/start", "application/x-www-form-urlencoded", $"hashes={hash}");
			Console.WriteLine("done");

			//
			// Wait for start
			//
			WaitForAnyState(hash, "start", new string[] { "stalledUP" });

			return hash;
		}

		public static Dictionary<string, int> GetFiles(string hash)
		{
			Console.Write("Get files...");
			string response = Tools.Query($"{ClientUrl}/api/v2/torrents/files?hash={hash}");
			Console.WriteLine("done");

			return JArray.Parse(response).ToDictionary(file => (string)file["name"], file => (int)file["index"]);
		}

		public static float DownloadFile(string hash, int index)
		{
			string response;

			response = Tools.Query($"{ClientUrl}/api/v2/torrents/info?hashes={hash}");
			dynamic torrent = JsonConvert.DeserializeObject<dynamic>(response)[0];
			string save_path = (string)torrent["save_path"];

			response = Tools.Query($"{ClientUrl}/api/v2/torrents/files?hash={hash}&indexes={index}");
			dynamic file = JsonConvert.DeserializeObject<dynamic>(response)[0];

			if ((int)file["priority"] == 0)
			{
				Tools.QueryPost($"{ClientUrl}/api/v2/torrents/filePrio", "application/x-www-form-urlencoded", $"hash={hash}&id={index}&priority=1");
				return 0.0F;
			}

			float progress = (float)file["progress"] * 100.0F;

			if (progress >= 100.0F)
			{
				string name = (string)file["name"];
				string filename = Path.Combine(save_path, name.Replace("/", "\\"));

				try
				{
					using (var stream = new FileStream(filename, FileMode.Open, FileAccess.Read, FileShare.Read))
					{
					}
				}
				catch (IOException)
				{
					progress = 99.99F;
				}
			}

			return progress;
		}

		public static void WaitForAnyState(string hash, string message, string[] states)
		{
			HashSet<string> stateSet = new HashSet<string>(states);

			Console.Write($"Waiting for {message}...");
			string state = null;
			while (stateSet.Contains(state) == false)
			{
				if (state != null)
					Thread.Sleep(250);

				string response = Tools.Query($"{ClientUrl}/api/v2/torrents/info?hash={hash}");
				dynamic result = JsonConvert.DeserializeObject<dynamic>(response);

				state = ((JArray)result)[0]["state"].Value<string>();

				Console.Write(state + ".");
			}
			Console.WriteLine("done");
		}
	}
}
