using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Spludlow.MameAO
{
	public class QBitTorrent
	{
		public static string ClientUrl = "http://localhost:8080";

		private static Dictionary<string, Dictionary<string, int>> _FileIndexes = new Dictionary<string, Dictionary<string, int>>();

		public static FileDetail Download(string core, string type, string path)
		{
			string version = Version();
			if (version == null)
				throw new ApplicationException("QBitTorrent API not available");

			dynamic item = TorrentDetails(core, type, true);

			string hash = ((string)item.hash).ToLower();

			if (AllHashes().Contains(hash) == false)
			{
				Console.WriteLine($"need:\t{hash}");

				item = TorrentDetails(core, type, false);

				byte[] torrent;
				using (var targetStream = new MemoryStream())
				{
					using (var sourceStream = new MemoryStream(System.Convert.FromBase64String((string)item.torrent)))
						using (var zipArchive = new ZipArchive(sourceStream))
							using (var zipStream = zipArchive.Entries[0].Open())
								zipStream.CopyTo(targetStream);

					torrent = targetStream.ToArray();
				}

				AddTorrent(torrent);
			}
			else
			{
				Console.WriteLine($"have:\t{hash}");
			}

			dynamic torrent_info = QBitTorrent.TorrentInfo(hash);
			string save_path = @"\\?\" + (string)torrent_info.save_path;

			var fileIndexes = FileIndexes(hash);

			if (fileIndexes.ContainsKey(path) == false)
				return null;

			int index = fileIndexes[path];

			dynamic file = File(hash, index);

			if ((int)file["priority"] == 0)
				FilePriorityDownload(hash, index);

			while (true)
			{
				double percent_complete = (double)file["progress"] * 100.0;

				Console.WriteLine($"QTorrent:\t{DateTime.Now}\t{(long)file.size}\t{percent_complete}");	//	TODO show details

				if (percent_complete == 100.0)
					break;

				Thread.Sleep(1000);

				file = File(hash, index);
			}

			string filename = Path.Combine(save_path, ((string)file["name"]).Replace("/", "\\"));

			return new FileDetail(filename, (long)file["size"]);
		}


		public static dynamic TorrentDetails(string core, string type, bool peek)
		{
			string url = $"https://data.spludlow.co.uk/api/torrents/{core}";
			if (peek == true)
				url += ".peek";

			dynamic json = JsonConvert.DeserializeObject<dynamic>(Tools.FetchTextCached(url) ?? throw new ApplicationException("Can't fetch Torrent Details"));
			string body = Decrypt((string)json.body, (string)json.iv);
			return JArray.Parse(body).Single(i => i.Value<string>("type") == type);
		}


		private static readonly string PayloadKey = "RRt08v+YWc2+910RGOhZO7DrNVnHKae8MDJyJNOd950=";
		private static string Decrypt(string input, string iv)
		{
			using (var aes = Aes.Create())
			{
				aes.Key = System.Convert.FromBase64String(PayloadKey);
				aes.IV = System.Convert.FromBase64String(iv);
				aes.Mode = CipherMode.CBC;
				aes.Padding = PaddingMode.PKCS7;

				using (var decryptor = aes.CreateDecryptor())
					using (var stream = new MemoryStream(System.Convert.FromBase64String(input)))
						using (var cryStream = new CryptoStream(stream, decryptor, CryptoStreamMode.Read))
							using (var reader = new StreamReader(cryStream))
								return reader.ReadToEnd();
			}
		}

		public static string Version()
		{
			try
			{
				return Tools.Query($"{ClientUrl}/api/v2/app/version");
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

		public static HashSet<string> AllHashes()
		{
			string response = Tools.Query($"{ClientUrl}/api/v2/torrents/info");
			JArray torrents = JsonConvert.DeserializeObject<JArray>(response);
			return torrents.Select(item => (string)item["hash"]).ToHashSet();
		}

		public static dynamic TorrentInfo(string hash)
		{
			string response = Tools.Query($"{ClientUrl}/api/v2/torrents/info?hashes={hash}");
			JArray torrents = JsonConvert.DeserializeObject<JArray>(response);
			if (torrents.Count == 0)
				throw new ApplicationException($"Torrent not found: {hash}");
			return torrents[0];
		}

		public static Dictionary<string, int> FileIndexes(string hash)
		{
			if (_FileIndexes.ContainsKey(hash) == false)
			{
				var response = Tools.Query($"{ClientUrl}/api/v2/torrents/files?hash={hash}");
				var torrents_files = JArray.Parse(response);

				_FileIndexes.Add(hash,
					torrents_files.ToDictionary(file => {
						string name = (string)file["name"];
						name = name.Substring(name.IndexOf('/') + 1);
						return name.Replace("/", "\\");
					}, file => (int)file["index"]));
			}

			return _FileIndexes[hash];
		}

		public static dynamic File(string hash, int index)
		{
			JArray files = JsonConvert.DeserializeObject<JArray>(Tools.Query($"{ClientUrl}/api/v2/torrents/files?hash={hash}&indexes={index}"));
			if (files.Count == 0)
				throw new ApplicationException($"File not found: {hash}, {index}");
			return files[0];
		}

		public static void FilePriorityDownload(string hash, int index)
		{
			Tools.QueryPost($"{ClientUrl}/api/v2/torrents/filePrio", "application/x-www-form-urlencoded", $"hash={hash}&id={index}&priority=1");
		}

		public static void AddTorrent(byte[] torrent)
		{
			string hash;
			string response;
			dynamic result;

			//
			// Add torrent
			//
			using (var formData = new MultipartFormDataContent())
			{
				using (var fileContent = new ByteArrayContent(torrent))
				{
					fileContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/x-bittorrent");
					formData.Add(fileContent, "torrents", "torrent.torrent");

					var addResponse = Globals.HttpClient.PostAsync($"{ClientUrl}/api/v2/torrents/add", formData).Result;
					addResponse.EnsureSuccessStatusCode();

					response = addResponse.Content.ReadAsStringAsync().Result;
					result = JsonConvert.DeserializeObject<dynamic>(response);
				}
			}

			JArray added_torrent_ids = result.added_torrent_ids;

			if (added_torrent_ids == null || added_torrent_ids.Count != 1)
				throw new ApplicationException($"added_torrent_ids not found:\t{response}");

			hash = added_torrent_ids[0].Value<string>();

			//
			// Wait for available on API
			//
			Console.Write($"Waiting for API ready...");
			while (true)
			{
				response = Tools.Query($"{ClientUrl}/api/v2/torrents/info?hashes={hash}");
				var infos = JArray.Parse(response);

				if (infos.Count == 1)
					break;

				Console.Write(".");
				Thread.Sleep(250);
			}
			Console.WriteLine("done");

			//
			// Wait for metadata
			//
			Console.Write($"Waiting for metadata...");
			while (true)
			{
				response = Tools.Query($"{ClientUrl}/api/v2/torrents/properties?hash={hash}");
				var properties = JObject.Parse(response);

				if (properties["has_metadata"].Value<bool>() == true)
					break;

				Console.Write(".");
				Thread.Sleep(250);
			}
			Console.WriteLine("done");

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
			WaitForAnyState(hash, "stop", new string[] { "stalledUP", "stoppedDL" });

			//
			// Get all files
			//
			Console.Write("Get files...");
			response = Tools.Query($"{ClientUrl}/api/v2/torrents/files?hash={hash}");
			Console.WriteLine("done");

			var torrents_files = JArray.Parse(response);
			var ids = torrents_files.Select(file => (int)file["index"]);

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

				string response = Tools.Query($"{ClientUrl}/api/v2/torrents/info?hashes={hash}");
				JArray result = JsonConvert.DeserializeObject<JArray>(response);

				if (result.Count == 0)
					throw new ApplicationException($"torrent not found:\t{hash}");

				state = result[0]["state"].Value<string>();

				Console.Write(state + ".");
			}
			Console.WriteLine("done");
		}

	}
}
