using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;

using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Data.SQLite;

namespace Spludlow.MameAO
{
	internal class CoreFbNeo : ICore
	{
		string ICore.Name { get => "fbneo"; }
		string ICore.Version { get => _Version; }
		string ICore.Directory { get => _CoreDirectory; }
		string[] ICore.ConnectionStrings { get => new string[] { _ConnectionString }; }

		Dictionary<string, string> ICore.SoftwareListDescriptions { get => _SoftwareListDescriptions; }
		Dictionary<string, string[]> ICore.Filters { get => _Filters; }

		private string _RootDirectory = null;
		private string _CoreDirectory = null;

		private string _Version = null;

		private string _ConnectionString = null;

		private Dictionary<string, string> _SoftwareListDescriptions = new Dictionary<string, string>();

		private Dictionary<string, string[]> _Filters = null;

		private List<DataQueryProfile> _DataQueryProfiles = new List<DataQueryProfile>();

		public static Dictionary<string, string> _LookupSystemListInfo;
		public static Dictionary<string, string> _LookupSystemPrefix;
		public static Dictionary<string, string> _LookupPrefixSystem;


		static CoreFbNeo()
		{
			//	https://github.com/finalburnneo/FBNeo/blob/master/src/burner/win32/main.cpp

			_LookupSystemListInfo = new Dictionary<string, string>()	//	21
			{
				{ "32x",		"" },
				{ "arcade",     "" },
				{ "astrocade",  "" },
				{ "atari2600",	"" },
				{ "channelf",   "" },
				{ "coleco",     "" },
				{ "fds",        "" },
				{ "gamegear",   "gg" },
				{ "gba",        "" },
				{ "megadrive",  "md" },
				{ "msx",        "" },
				{ "neogeo",     "" },	//	not used subset of arcade
				{ "nes",        "" },
				{ "ngp",        "" },
				{ "pce",        "" },
				{ "sg1000",     "" },
				{ "sgx",        "" },
				{ "sms",        "" },
				{ "snes",       "" },
				{ "spectrum",   "" },
				{ "tg16",       "" },
			};
			_LookupSystemListInfo = _LookupSystemListInfo.ToDictionary(x => x.Key, x => string.IsNullOrEmpty(x.Value) ? x.Key : x.Value);


			_LookupSystemPrefix = new Dictionary<string, string>()	//	21
			{
				{ "32x",        "s32x_" },
				{ "arcade",     "" },
				{ "astrocade",  "astro_" },
				{ "atari2600",  "a26_" },
				{ "channelf",   "chf_" },
				{ "coleco",     "cv_" },
				{ "fds",        "fds_" },
				{ "gamegear",   "gg_" },
				{ "gba",        "gba_" },
				{ "megadrive",  "md_" },
				{ "msx",        "msx_" },
				{ "neogeo",     "neogeo_" },	//	not used subset of arcade
				{ "nes",        "nes_" },
				{ "ngp",        "ngp_" },
				{ "pce",        "pce_" },
				{ "sg1000",     "sg1k_" },
				{ "sgx",        "sgx_" },
				{ "sms",        "sms_" },
				{ "snes",       "snes_" },
				{ "spectrum",   "spec_" },
				{ "tg16",       "tg_" },
			};
			_LookupPrefixSystem = _LookupSystemPrefix.ToDictionary(x => x.Value, x => x.Key);
		}

		void ICore.Initialize(string directory, string version)
		{
			//	TODO: validate version
			_RootDirectory = directory;
			Directory.CreateDirectory(_RootDirectory);

			if (version != "0")
				_Version = version;
		}

		int ICore.Get()
		{
			string releasesJson = Tools.FetchTextCached("https://api.github.com/repos/finalburnneo/FBNeo/releases") ?? throw new ApplicationException("Unanle to get core's github releases");

			dynamic releases = JsonConvert.DeserializeObject<dynamic>(releasesJson);

			string downloadUrl = null;

			foreach (dynamic release in releases)
			{
				if ((string)release.name == "nightly release")
				{
					_Version = ((DateTime)release.published_at).ToString("s").Replace(":", "-");

					foreach (dynamic asset in release.assets)
					{
						if ((string)asset.name == "windows-x86_64.zip")
							downloadUrl = (string)asset.browser_download_url;
					}
				}
			}

			if (downloadUrl == null)
				throw new ApplicationException("Did not find download asset");

			_CoreDirectory = Path.Combine(_RootDirectory, _Version);
			Directory.CreateDirectory(_CoreDirectory);

			if (File.Exists(Path.Combine(_CoreDirectory, "fbneo64.exe")) == true)
				return 0;

			using (TempDirectory tempDir = new TempDirectory())
			{
				string archiveFilename = Path.Combine(tempDir.Path, "fbneo.zip");

				Console.Write($"Downloading {downloadUrl} {archiveFilename} ...");
				Tools.Download(downloadUrl, archiveFilename, 1);
				Console.WriteLine("...done");

				Console.Write($"Extract 7-Zip {archiveFilename} {_CoreDirectory} ...");
				ZipFile.ExtractToDirectory(archiveFilename, _CoreDirectory);
				Console.WriteLine("...done");
			}

			return 1;
		}

		void ICore.Xml()
		{
			if (_Version == null)
				_Version = FBNeoGetLatestDownloadedVersion(_RootDirectory);
			_CoreDirectory = Path.Combine(_RootDirectory, _Version);

			string completeFilename = Path.Combine(_CoreDirectory, "_fbneo.xml");

			if (File.Exists(completeFilename) == true)
				return;

			//
			// Extract XML
			//
			string iniFileData = $"nIniVersion 0x7FFFFF{Environment.NewLine}bSkipStartupCheck 1{Environment.NewLine}";
			string configDirectory = Path.Combine(_CoreDirectory, "config");
			Directory.CreateDirectory(configDirectory);
			File.WriteAllText(Path.Combine(configDirectory, "fbneo64.ini"), iniFileData);

			foreach (var system in _LookupSystemListInfo.Keys)
			{
				string filename = Path.Combine(_CoreDirectory, $"_{system}.xml");
				if (File.Exists(filename) == true)
					continue;

				string arguments = system == "arcade" ? "-listinfo" : $"-listinfo{_LookupSystemListInfo[system]}only";

				StringBuilder output = new StringBuilder();

				ProcessStartInfo startInfo = new ProcessStartInfo(Path.Combine(_CoreDirectory, "fbneo64.exe"))
				{
					Arguments = arguments,
					WorkingDirectory = _CoreDirectory,
					UseShellExecute = false,
					RedirectStandardOutput = true,
					RedirectStandardError = true,
					StandardOutputEncoding = Encoding.UTF8,
				};

				using (Process process = new Process())
				{
					process.StartInfo = startInfo;

					process.OutputDataReceived += new DataReceivedEventHandler((sender, e) => output.AppendLine(e.Data));
					process.ErrorDataReceived += new DataReceivedEventHandler((sender, e) => Console.WriteLine(e.Data));

					process.Start();
					process.BeginOutputReadLine();
					process.BeginErrorReadLine();
					process.WaitForExit();

					if (process.ExitCode != 0)
						throw new ApplicationException($"FBNeo Extract bad exit code: {process.ExitCode}");
				}

				File.WriteAllText(filename, output.ToString(), Encoding.UTF8);
			}

			//
			// Combine XML
			//
			XmlDocument xmlDocument = new XmlDocument();

			XmlElement datafilesElement = xmlDocument.CreateElement("datafiles");
			xmlDocument.AppendChild(datafilesElement);

			XmlAttribute attribute = xmlDocument.CreateAttribute("version");
			attribute.Value = _Version;
			datafilesElement.Attributes.Append(attribute);

			foreach (string system in _LookupSystemListInfo.Keys)
			{
				string systemFilename = Path.Combine(_CoreDirectory, $"_{system}.xml");

				XmlDocument systemDocument = new XmlDocument();
				systemDocument.Load(systemFilename);

				foreach (XmlNode sourceNode in systemDocument.GetElementsByTagName("datafile"))
				{
					XmlNode targetNode = xmlDocument.ImportNode(sourceNode, true);

					attribute = xmlDocument.CreateAttribute("key");
					attribute.Value = system;
					targetNode.Attributes.Append(attribute);

					datafilesElement.AppendChild(targetNode);
				}

				File.Delete(systemFilename);
			}

			XmlWriterSettings settings = new XmlWriterSettings
			{
				OmitXmlDeclaration = false,
				Indent = true,
				IndentChars = "\t",
			};
			using (XmlWriter xmlWriter = XmlWriter.Create(completeFilename, settings))
			{
				xmlDocument.Save(xmlWriter);
			}
		}

		void ICore.Json()
		{
			if (_Version == null)
				_Version = FBNeoGetLatestDownloadedVersion(_RootDirectory);
			_CoreDirectory = Path.Combine(_RootDirectory, _Version);

			foreach (string xmlFilename in Directory.GetFiles(_CoreDirectory, "_*.xml"))
			{
				Console.WriteLine(xmlFilename);

				string jsonFilename = xmlFilename.Substring(0, xmlFilename.Length - 4) + ".json";

				if (File.Exists(jsonFilename) == false)
					Tools.XML2JSON(xmlFilename, jsonFilename);
			}
		}

		void ICore.SQLite()
		{
			if (_Version == null)
				_Version = FBNeoGetLatestDownloadedVersion(_RootDirectory);
			_CoreDirectory = Path.Combine(_RootDirectory, _Version);

			string sqlLiteFilename = Path.Combine(_CoreDirectory, "_fbneo.sqlite");

			if (File.Exists(sqlLiteFilename) == true)
				return;

			DataSet dataSet = FBNeoDataSet(_CoreDirectory, false);

			string connectionString = Database.MakeSQLiteConnectionString(sqlLiteFilename);

			Console.Write($"Creating SQLite database {sqlLiteFilename} ...");
			Database.DataSet2SQLite("fbneo", connectionString, dataSet);
			Console.WriteLine("... done");
		}

		void ICore.SQLiteAo()
		{
			if (_Version == null)
				_Version = FBNeoGetLatestDownloadedVersion(_RootDirectory);
			_CoreDirectory = Path.Combine(_RootDirectory, _Version);

			string sqlLiteFilename = Path.Combine(_CoreDirectory, "_fbneo.sqlite");

			_ConnectionString = Database.MakeSQLiteConnectionString(sqlLiteFilename);

			if (File.Exists(sqlLiteFilename) == false  || (Cores.GetAoMetaDataAssemblyVersion(_ConnectionString) != Globals.AssemblyVersion))
			{
				if (File.Exists(sqlLiteFilename) == true)
				{
					Console.WriteLine($"Delete SQLite database from old version {sqlLiteFilename}");
					File.Delete(sqlLiteFilename);
				}

				DataSet dataSet = FBNeoDataSet(_CoreDirectory, true);

				foreach (string[] rename in new string[][] { new string[] { "game", "machine" }, new string[] { "video", "display" } })
				{
					foreach (DataTable table in dataSet.Tables)
					{
						foreach (DataColumn column in table.Columns.Cast<DataColumn>().Where(col => col.ColumnName == $"{rename[0]}_id"))
							column.ColumnName = $"{rename[1]}_id";

						if (table.TableName == rename[0])
							table.TableName = rename[1];
					}
				}

				dataSet.Tables["machine"].Columns.Add("ismechanical", typeof(string));

				Cores.AddAoMetaData(dataSet, Globals.AssemblyVersion);

				Cores.AddExtraAoData(dataSet, Globals.AssemblyVersion);

				foreach (DataRow datafileRow in dataSet.Tables["datafile"].Rows)
				{
					string datafile_name = (string)datafileRow["name"];
					foreach (DataRow machineRow in dataSet.Tables["machine"].Select($"datafile_id = {(long)datafileRow["datafile_id"]}"))
					{
						machineRow["ao_type"] = machineRow.Field<string>("isbios") == "yes" ? "device" : datafile_name;
					}
				}

				HashLookupSetDataSet(dataSet, HashLookupGetWeb());

				Console.Write($"Creating SQLite database {sqlLiteFilename} ...");
				Database.DataSet2SQLite("fbneo", _ConnectionString, dataSet);
				Console.WriteLine("... done");
			}

			//
			// Cache softwarelists for description
			//
			_SoftwareListDescriptions = new Dictionary<string, string>();

			foreach (DataRow row in Database.ExecuteFill(_ConnectionString, "SELECT [name], [description] FROM [datafile] ORDER BY [description]").Rows)
				_SoftwareListDescriptions.Add((string)row["name"], (string)row["description"]);


			_Filters = Cores.GetFilters(_ConnectionString);
		}

		List<DataQueryProfile> ICore.GetDataQueryProfiles()
		{
			if (_DataQueryProfiles.Count == 0)
			{
				var table = Database.ExecuteFill(_ConnectionString, "SELECT [name], [description] FROM [datafile] WHERE ([name] != 'neogeo') ORDER BY [name]");

				foreach (DataRow row in table.Rows)
				{
					string name = row.Field<string>("name");
					string description = row.Field<string>("description");

					_DataQueryProfiles.Add(new DataQueryProfile()
					{
						Key = name,
						Text = name.Substring(0, 1).ToUpper() + name.Substring(1),
						Decription = description,
					});
				}

				_DataQueryProfiles.Add(new DataQueryProfile(){ Key = "everything", Text = "Everything", Decription = "Every Machine" });
				_DataQueryProfiles.Add(new DataQueryProfile() { Key = "favorites", Text = "Favorites", Decription = "Favorite Machines" });
			}

			return _DataQueryProfiles;
		}

		public static DataSet GetDatDataSet()
		{
			//Dictionary<string, string> sha1Lookup = new Dictionary<string, string>();

			//var datDataSet = GetDatDataSet();

			//foreach (DataRow datafileRow in datDataSet.Tables["datafile"].Rows)
			//{
			//	long datafile_id = (long)datafileRow["datafile_id"];
			//	string datafile_name = (string)datafileRow["name"];
			//	foreach (DataRow machineRow in datDataSet.Tables["machine"].Select($"datafile_id = {datafile_id}"))
			//	{
			//		long machine_id = (long)machineRow["machine_id"];
			//		string machine_name = (string)machineRow["name"];
			//		foreach (DataRow romRow in datDataSet.Tables["rom"].Select($"machine_id = {machine_id}"))
			//		{
			//			string rom_name = (string)romRow["name"];
			//			string crc = (string)romRow["crc"];
			//			string sha1 = (string)romRow["sha1"];

			//			sha1Lookup.Add($"{datafile_name}\t{machine_name}\t{rom_name}\t{crc}", sha1);
			//		}
			//	}
			//}

			dynamic info = BitTorrent.DomeInfo();

			var torrents = ((JArray)info.torrents).Where(token => ((string)token["core"]) == "fbneo").ToArray();
			if (torrents.Length != 1)
				throw new ApplicationException($"Did not find single fbneo torrent: {torrents.Length}");

			var datUrl = (string)torrents[0]["dat"];

			string datName = Path.GetFileNameWithoutExtension(datUrl);

			string datCacheFilename = Path.Combine(Globals.CacheDirectory, datName + ".xml");

			XElement datafilesElement;
			if (File.Exists(datCacheFilename) == false)
			{
				using (TempDirectory tempDir = new TempDirectory())
				{
					string datZipFilename = Path.Combine(tempDir.Path, "dat.zip");

					Console.Write($"Downloading {datUrl} {datZipFilename} ...");
					Tools.Download(datUrl, datZipFilename);
					Console.WriteLine("...done");

					string datDirectory = Path.Combine(tempDir.Path, "dats");
					Directory.CreateDirectory(datDirectory);

					Console.Write($"Extracting {datZipFilename} {datDirectory} ...");
					ZipFile.ExtractToDirectory(datZipFilename, datDirectory);
					Console.WriteLine("...done");

					datafilesElement = new XElement("datafiles");

					foreach (string xmlFilename in Directory.GetFiles(datDirectory, "*.dat"))
					{
						var datafileElement = XElement.Load(xmlFilename, LoadOptions.None);

						//	Move header
						foreach (var itemElement in datafileElement.Element("header").Elements())
							datafileElement.SetAttributeValue(itemElement.Name, itemElement.Value);
						datafileElement.Element("header").Remove();

						datafilesElement.Add(datafileElement);
					}

					datafilesElement.Save(datCacheFilename);
				}
			}
			else
			{
				datafilesElement = XElement.Load(datCacheFilename, LoadOptions.None);
			}

			DataSet dataSet = new DataSet();
			ReadXML.ImportXMLWork(datafilesElement, dataSet, null, null);

			return dataSet;
		}

		void ICore.AllSHA1(HashSet<string> hashSet)
		{
			if (_Version == null)
				_Version = FBNeoGetLatestDownloadedVersion(_RootDirectory);
			_CoreDirectory = Path.Combine(_RootDirectory, _Version);

			string sqlLiteFilename = Path.Combine(_CoreDirectory, "_fbneo.sqlite");
			_ConnectionString = Database.MakeSQLiteConnectionString(sqlLiteFilename);

			Console.Write($"Load all database SHA1 ...");
			Cores.AllSHA1(hashSet, _ConnectionString, new string[] { "rom", "disk" });
			Console.WriteLine("...done");
		}

		public static string PlaceFbNeo(ICore core, string line)
		{
			string[] parts = line.Split('@');

			if (parts.Length == 3 && parts[2] == "fbneo")
				parts = parts.Take(2).ToArray();

			if (parts.Length != 2)
				throw new ApplicationException("Bad Line");

			string datafile_name = parts[1];
			string machine_name = parts[0];

			SQLiteConnection connection = new SQLiteConnection(core.ConnectionStrings[0]);

			Globals.WorkerTaskReport = Reports.PlaceReportTemplate();

			Dictionary<string, IEnumerable<DataRow>> machineNameRomRows = new Dictionary<string, IEnumerable<DataRow>>();
			Dictionary<string, IEnumerable<DataRow>> machineNameDiskRows = new Dictionary<string, IEnumerable<DataRow>>();
			string machine_description = null;

			DateTime when = DateTime.Now;

			string romof = machine_name;
			while (romof != null)
			{
				DataTable machineTable;
				using (SQLiteCommand command = new SQLiteCommand(
					"SELECT [machine].[machine_id], [machine].[description], [machine].[romof] FROM [datafile] INNER JOIN [machine] ON [datafile].[datafile_id] = [machine].[datafile_id] " +
					"WHERE ([machine].[name] = @machine_name AND [datafile].[name] = @datafile_name)", connection))
				{
					command.Parameters.AddWithValue("@datafile_name", datafile_name);
					command.Parameters.AddWithValue("@machine_name", romof);

					machineTable = Database.ExecuteFill(command);
				}

				if (machineTable.Rows.Count == 0)
					throw new ApplicationException($"Machine not found {datafile_name} / {machine_name}");

				DataTable romTable;
				using (SQLiteCommand command = new SQLiteCommand(
					"SELECT [rom].* FROM [datafile] INNER JOIN [machine] ON [datafile].[datafile_id] = [machine].[datafile_id] INNER JOIN [rom] ON [machine].[machine_id] = [rom].[machine_id] " +
					"WHERE ([datafile].[name] = @datafile_name AND [machine].[name] = @machine_name AND [crc] IS NOT NULL);", connection))
				{
					command.Parameters.AddWithValue("@datafile_name", datafile_name);
					command.Parameters.AddWithValue("@machine_name", romof);

					romTable = Database.ExecuteFill(command);
				}
				if (romTable.Rows.Count > 0)
					machineNameRomRows.Add(romof, romTable.AsEnumerable());

				DataTable diskTable;
				using (SQLiteCommand command = new SQLiteCommand(
					"SELECT [disk].* FROM [datafile] INNER JOIN [machine] ON [datafile].[datafile_id] = [machine].[datafile_id] INNER JOIN DISK ON [machine].[machine_id] = [disk].[machine_id] " +
					"WHERE ([datafile].[name] = @datafile_name AND [machine].[name] = @machine_name AND [sha1] IS NOT NULL);", connection))
				{
					command.Parameters.AddWithValue("@datafile_name", datafile_name);
					command.Parameters.AddWithValue("@machine_name", romof);

					diskTable = Database.ExecuteFill(command);
				}
				if (diskTable.Rows.Count > 0)
					machineNameDiskRows.Add(romof, diskTable.AsEnumerable());

				if (romof == machine_name)
					machine_description = (string)machineTable.Rows[0]["description"];

				romof = machineTable.Rows[0].Field<string>("romof");
			}

			Tools.ConsoleHeading(1, new string[] { machine_description, String.Join(", ", machineNameRomRows.Keys), core.Directory });

			Place._BtStarted = false;   //	TODO tidy up

			//
			// Download ROM
			//
			foreach (string name in machineNameRomRows.Keys)
			{
				IEnumerable<DataRow> romRows = machineNameRomRows[name];

				string[] info = new string[] { "fbneo", datafile_name, name };

				bool download = false;

				foreach (DataRow romRow in romRows)
				{
					string sha1 = romRow.Field<string>("sha1");

					bool required = false;
					if (sha1 != null && Globals.RomHashStore.Exists(sha1) == false)
					{
						required = true;
						download = true;
					}

					Globals.WorkerTaskReport.Tables["Require"].Rows.Add(when, info[0], info[1], info[2], sha1, required, name);
				}

				if (download == true)
				{
					Place.StartBitTorrent();    //	TODO tidy up

					var btFile = BitTorrent.SoftwareRom(core.Name, datafile_name, name);
					if (btFile != null)
						Place.DownloadImportFiles(btFile.Filename, btFile.Length, info);
				}
			}

			//
			// Download DISK
			//
			foreach (string name in machineNameDiskRows.Keys)
			{
				IEnumerable<DataRow> diskRows = machineNameDiskRows[name];

				string[] info = new string[] { "fbneo disk", datafile_name, name };

				foreach (DataRow diskRow in diskRows)
				{
					string disk_name = (string)diskRow["name"];
					string sha1 = (string)diskRow["sha1"];
					bool required = Globals.DiskHashStore.Exists(sha1) == false;

					Globals.WorkerTaskReport.Tables["Require"].Rows.Add(when, info[0], info[1], info[2], sha1, required, name);

					if (required == true)
					{
						Place.StartBitTorrent();    //	TODO tidy up

						var btFile = BitTorrent.SoftwareDisk(core.Name, datafile_name, name, disk_name);
						if (btFile != null)
							Place.DownloadImportDisk(btFile.Filename, btFile.Length, sha1, info);
					}
				}
			}

			int missingCount = 0;

			//
			// Place ROM
			//
			foreach (string name in machineNameRomRows.Keys)
			{
				IEnumerable<DataRow> romRows = machineNameRomRows[name];

				string[] info = new string[] { "fbneo", datafile_name, name };

				if (romRows.Any() == false)
					continue;

				bool sha1NotKnown = romRows.Any(row => row.Field<string>("sha1") == null);

				if (sha1NotKnown == true)
				{
					Console.WriteLine($"!!! SHA1 not known, can not use:\t{name}");
					++missingCount;
					continue;
				}

				string romDirectory = Path.Combine(core.Directory, "roms", datafile_name, name);

				missingCount += Place.PlaceAssetFiles(romRows, Globals.RomHashStore, romDirectory, null, info, PlaceMethod.Zip);
			}

			//
			// Place DISK
			//
			foreach (string name in machineNameDiskRows.Keys)
			{
				IEnumerable<DataRow> diskRows = machineNameDiskRows[name];

				string[] info = new string[] { "fbneo disk", datafile_name, name };

				Dictionary<string, string> targetFilenameSourceFilenames = new Dictionary<string, string>();

				foreach (DataRow diskRow in diskRows)
				{
					string disk_name = (string)diskRow["name"];
					string sha1 = (string)diskRow["sha1"];
					bool have = Globals.DiskHashStore.Exists(sha1);
					string filename = Path.Combine(core.Directory, "support", "hdd", _LookupSystemPrefix[datafile_name] + name, disk_name + ".chd");
					bool place = have == true && File.Exists(filename) == false;

					if (have == false)
						++missingCount;

					Globals.WorkerTaskReport.Tables["Place"].Rows.Add(when, info[0], info[1], info[2], sha1, place, have, name);

					if (place == true)
						targetFilenameSourceFilenames.Add(filename, Globals.DiskHashStore.Filename(sha1));
				}

				if (targetFilenameSourceFilenames.Count > 0)
					Place.PlaceFiles(targetFilenameSourceFilenames, null, Globals.LinkingEnabled == true ? PlaceMethod.Link : PlaceMethod.Copy);
			}

			if (Globals.Settings.Options["PlaceReport"] == "Yes")
				Globals.Reports.SaveHtmlReport(Globals.WorkerTaskReport, $"Place Assets {machine_name} {datafile_name}");

			if (missingCount > 0)
			{
				Console.WriteLine($"Missing assets not running fbneo:\t{machine_name}");
				return null;
			}

			return $"{_LookupSystemPrefix[datafile_name]}{machine_name}";
		}

		void ICore.MsAccess()
        {
			if (_Version == null)
				_Version = FBNeoGetLatestDownloadedVersion(_RootDirectory);
			_CoreDirectory = Path.Combine(_RootDirectory, _Version);

			Cores.MsAccess(new string[] { Path.Combine(_CoreDirectory, "_fbneo.xml") });
        }
        void ICore.Zips()
        {
			if (_Version == null)
				_Version = FBNeoGetLatestDownloadedVersion(_RootDirectory);
			_CoreDirectory = Path.Combine(_RootDirectory, _Version);

			Cores.Zips(_CoreDirectory);
		}

		public static string FBNeoGetLatestDownloadedVersion(string directory)
		{
			List<string> versions = new List<string>();

			foreach (string versionDirectory in Directory.GetDirectories(directory))
			{
				string version = Path.GetFileName(versionDirectory);

				if (File.Exists(Path.Combine(versionDirectory, "fbneo64.exe")) == false)
					continue;

				versions.Add(version);
			}

			if (versions.Count == 0)
				throw new ApplicationException($"No FBNeo versions found in '{directory}'.");

			versions.Sort();

			return versions.Last();
		}

		public static DataSet FBNeoDataSet(string directory, bool skipNeoGeo)
		{
			Dictionary<string, string> subsets = new Dictionary<string, string>()
			{
				{ "fbneo", "Emulator for Arcade Games & Select Consoles" },
			};

			HashSet<string> datafileSkipColumns = new HashSet<string>(new string[] { "category", "homepage", "url", "clrmamepro" });

			XElement subsetsElement = new XElement("subsets");

			foreach (var subset in subsets)
			{
				XElement subsetElement = new XElement("subset");
				subsetElement.SetAttributeValue("name", subset.Key);
				subsetElement.SetAttributeValue("description", subset.Value);

				XElement datafilesElement = XElement.Load(Path.Combine(directory, "_fbneo.xml"), LoadOptions.None);

				foreach (var datafileElement in datafilesElement.Elements("datafile"))
				{
					if (skipNeoGeo == true && datafileElement.Attribute("key").Value == "neogeo")
						continue;

					foreach (var itemElement in datafileElement.Element("header").Elements())
						if (datafileSkipColumns.Contains(itemElement.Name.LocalName) == false)
							datafileElement.SetAttributeValue(itemElement.Name, itemElement.Value);
					datafileElement.Element("header").Remove();

					string description = datafileElement.Attribute("name").Value;
					int index = description.IndexOf('-');
					if (index != -1)
						description = description.Substring(index + 1).Trim();

					datafileElement.SetAttributeValue("name", datafileElement.Attribute("key").Value);
					datafileElement.SetAttributeValue("description", description);
					datafileElement.Attribute("key").Remove();

					subsetElement.Add(datafileElement);
				}

				subsetsElement.Add(subsetElement);
			}

			DataSet dataSet = new DataSet();
			ReadXML.ImportXMLWork(subsetsElement, dataSet, null, null);

			foreach (string dummyColumn in new string[] { "sha1", "md5" })
				dataSet.Tables["rom"].Columns.Add(dummyColumn, typeof(string));

			return dataSet;
		}

		public static void UtilMakeZipsFromOtherCore()
		{
			string fbNeoFilename = @"C:\GIT\mame-ao\bin\Debug\fbneo\2026-10-10T05-54-14\_fbneo.sqlite";
			string otherFilename = @"C:\GIT\mame-ao\bin\Debug\mame\0289\_software.sqlite";

			string targetDirectory = @"C:\tmp\FBNeo found\gba";

			var store = new HashStore(@"E:\STORE_ROM", Tools.SHA1HexFile);

			SQLiteConnection fbNeoConnection = new SQLiteConnection(Database.MakeSQLiteConnectionString(fbNeoFilename));
			var fbNeoTable = Database.ExecuteFill(fbNeoConnection, @"
				SELECT
					datafile.name AS datafile_name,
					machine.name AS machine_name,
					rom.name AS rom_name,
					rom.size,
					rom.crc
				FROM
					(
						datafile
						INNER JOIN machine ON datafile.datafile_id = machine.datafile_id
					)
					INNER JOIN rom ON machine.machine_id = rom.machine_id
				WHERE
					(
						((datafile.name) = 'gba')
						AND ((rom.merge) IS NULL)
						AND (
							(rom.sha1) IS NULL
							OR (rom.sha1) = ''
						)
					)
				ORDER BY
					datafile.name,
					machine.name,
					rom.name;
			");

			SQLiteConnection otherConnection = new SQLiteConnection(Database.MakeSQLiteConnectionString(otherFilename));
			var otherTable = Database.ExecuteFill(otherConnection, @"
				SELECT
					softwarelist.name,
					software.name AS software_name,
					rom.name AS rom_name,
					rom.size,
					rom.crc,
					rom.sha1
				FROM
					(
						(
							(
								softwarelist
								INNER JOIN software ON softwarelist.softwarelist_id = software.softwarelist_id
							)
							INNER JOIN part ON software.software_id = part.software_id
						)
						INNER JOIN dataarea ON part.part_id = dataarea.part_id
					)
					INNER JOIN rom ON dataarea.dataarea_id = rom.dataarea_id
				WHERE
					(((softwarelist.name) = 'gba'))
				ORDER BY
					softwarelist.name,
					software.name;
			");

			fbNeoTable.Columns.Add("from", typeof(string));

			foreach (DataRow row in fbNeoTable.Rows)
			{
				//string datafile_name = (string)row["datafile_name"];
				string machine_name = (string)row["machine_name"];
				string rom_name = (string)row["rom_name"];
				string size = (string)row["size"];
				string crc = (string)row["crc"];

				DataRow[] otherRows = otherTable.Select($"size = '{size}' AND crc = '{crc}'");

				if (otherRows.Length > 1)
					throw new ApplicationException("Multi match on CRC & Size");

				if (otherRows.Length == 1)
				{
					string other_software_name = (string)otherRows[0]["software_name"];
					string other_rom_name = (string)otherRows[0]["rom_name"];
					string sha1 = (string)otherRows[0]["sha1"];

					if (store.Exists(sha1) == false)
						throw new ApplicationException($"sha1 not in store:\t{sha1}");

					row["from"] = $"{other_software_name}\\{other_rom_name}";

					string zipFilename = Path.Combine(targetDirectory, machine_name + ".zip");

					//	!!! Only handles single rom in zip at the moment
					//File.Delete(zipFilename);
					if (File.Exists(zipFilename) == true)
						throw new ApplicationException($"ZIP already exists:\t{zipFilename}");

					using (var zipFile = ZipFile.Open(zipFilename, ZipArchiveMode.Create))
					{
						zipFile.CreateEntryFromFile(store.Filename(sha1), rom_name);
					}
				}
			}

			Tools.PopText(fbNeoTable);
		}

		void ICore.MSSql(string serverConnectionString, string[] databaseNames)
		{
			if (_Version == null)
				_Version = FBNeoGetLatestDownloadedVersion(_RootDirectory);
			_CoreDirectory = Path.Combine(_RootDirectory, _Version);

			DataSet dataSet = CoreFbNeo.FBNeoDataSet(_CoreDirectory, false);

			Database.DataSet2MSSQL(dataSet, serverConnectionString, databaseNames[0]);

			Database.MakeForeignKeys(serverConnectionString, databaseNames[0]);
		}

		void ICore.MSSqlPayload(string serverConnectionString, string[] databaseNames)
		{
			if (_Version == null)
				_Version = FBNeoGetLatestDownloadedVersion(_RootDirectory);

			OperationsDatish.FBNeoMSSQLPayloads(_RootDirectory, _Version, serverConnectionString, databaseNames[0]);
		}



		DataRow ICore.GetMachine(string machine_name) => Cores.GetMachine(_ConnectionString, machine_name);


		DataRow[] ICore.GetMachineDeviceRefs(string machine_name)
		{
			throw new NotImplementedException();
		}

		DataRow[] ICore.GetMachineDisks(DataRow machine)
		{
			throw new NotImplementedException();
		}

		DataRow[] ICore.GetMachineFeatures(DataRow machine)
		{
			throw new NotImplementedException();
		}

		DataRow[] ICore.GetMachineRoms(string machine_name)
		{
			throw new NotImplementedException();
		}

		DataRow[] ICore.GetMachineSamples(DataRow machine)
		{
			throw new NotImplementedException();
		}

		DataRow[] ICore.GetMachineSoftwareLists(DataRow machine)
		{
			throw new NotImplementedException();
		}

		HashSet<string> ICore.GetReferencedMachines(string machine_name)
		{
			throw new NotImplementedException();
		}

		string ICore.GetRequiredMedia(string machine_name, string softwarelist_name, string software_name)
		{
			throw new NotImplementedException();
		}

		DataRow ICore.GetSoftware(DataRow softwarelist, string software_name)
		{
			throw new NotImplementedException();
		}

		DataRow ICore.GetSoftware(string softwarelist_name, string software_name)
		{
			throw new NotImplementedException();
		}

		DataRow[] ICore.GetSoftwareDisks(DataRow software)
		{
			throw new NotImplementedException();
		}

		DataRow ICore.GetSoftwareList(string softwarelist_name)
		{
			throw new NotImplementedException();
		}

		DataRow[] ICore.GetSoftwareListsSoftware(DataRow softwarelist)
		{
			throw new NotImplementedException();
		}

		DataRow[] ICore.GetSoftwareRoms(DataRow software)
		{
			throw new NotImplementedException();
		}

		DataRow[] ICore.GetSoftwareSharedFeats(DataRow software)
		{
			throw new NotImplementedException();
		}

		DataTable ICore.QueryMachines(string profile, int offset, int limit, string search, string manufacturer, string[] status, string[] display, string[] players, string[] control, bool? mechanical, bool? clone, string order, string sort)
		{
			return Cores.QueryMachines(_ConnectionString, profile, offset, limit, search, manufacturer, status, display, players, control, mechanical, clone, order, sort);
		}

		DataTable ICore.QuerySoftware(string softwarelist_name, int offset, int limit, string search, string publisher, string order, string sort, string favorites_machine)
		{
			throw new NotImplementedException();
		}

		public static string HashLookupMakeKey(string datafile_name, string machine_name, string rom_name, string size, string crc)
		{
			return $"{datafile_name}\t{machine_name}\t{rom_name}\t{size}\t{crc}".ToLower();
		}

		public static void HashLookupSetDataSet(DataSet dataSet, Dictionary<string, string> lookup)
		{
			var rowLookups = Operations.PerformanceDictionaries(dataSet);

			Console.Write("Setting SHA1 ...");

			foreach (DataRow datafileRow in dataSet.Tables["datafile"].Rows)
			{
				long datafile_id = (long)datafileRow["datafile_id"];
				string datafile_name = (string)datafileRow["name"];
				foreach (DataRow machineRow in rowLookups["machine"][datafile_id])
				{
					long machine_id = (long)machineRow["machine_id"];
					string machine_name = (string)machineRow["name"];

					List<string> machines_names = new List<string>();

					string romof = machine_name;
					while (romof != null)
					{
						machines_names.Add(romof);
						var rows = rowLookups["machine"][datafile_id].Where(row => (string)row["name"] == romof).ToArray();
						romof = null;
						if (rows.Length == 1)
							romof = rows[0].IsNull("romof") ? null : (string)rows[0]["romof"];
					}

					foreach (DataRow romRow in rowLookups["rom"][machine_id])
					{
						if (romRow.IsNull("crc") == true)
							continue;

						string rom_name = (string)romRow["name"];
						string size = Int64.Parse((string)romRow["size"]).ToString();
						string crc = (string)romRow["crc"];
						string merge = romRow.Field<string>("merge");

						string key = HashLookupMakeKey(datafile_name, machine_name, rom_name, size, crc);

						if (lookup.ContainsKey(key) == true && String.IsNullOrEmpty(lookup[key]) == false)
							romRow["sha1"] = lookup[key];

						if (machines_names.Count > 1 && merge != null)
						{
							foreach (string romof_name in machines_names.Skip(1))
							{
								key = HashLookupMakeKey(datafile_name, romof_name, merge, size, crc);

								if (lookup.ContainsKey(key) == true && String.IsNullOrEmpty(lookup[key]) == false)
									romRow["sha1"] = lookup[key];
							}
						}
					}
				}
			}

			Console.WriteLine("... done");
		}

		private static void HashLookupUpdateDatabase(Dictionary<string, string> lookup)
		{
			DataSet dataSet = new DataSet();
			using (SQLiteConnection connection = new SQLiteConnection(Globals.Core.ConnectionStrings[0]))
			{
				foreach (string tableName in new string[] { "subsets", "subset", "datafile", "machine", "rom" })
				{
					DataTable table = Database.ExecuteFill(connection, $"SELECT * FROM [{tableName}]");
					table.TableName = tableName;
					dataSet.Tables.Add(table);
				}
			}

			var wantedRomIds = dataSet.Tables["rom"].Select("[crc] IS NOT NULL AND [sha1] IS NULL").Cast<DataRow>().Select(row => (long)row["rom_id"]).ToHashSet();

			HashLookupSetDataSet(dataSet, lookup);

			Console.Write("update sha1 in database ...");
			using (SQLiteConnection connection = new SQLiteConnection(Globals.Core.ConnectionStrings[0]))
			{
				using (SQLiteCommand command = new SQLiteCommand("UPDATE [rom] SET [sha1] = @sha1 WHERE [rom_id] = @rom_id", connection))
				{
					command.Parameters.Add("@sha1", DbType.String);
					command.Parameters.Add("@rom_id", DbType.Int64);

					connection.Open();

					SQLiteTransaction transaction = connection.BeginTransaction();
					try
					{
						foreach (DataRow romRow in dataSet.Tables["rom"].Select("[sha1] IS NOT NULL"))
						{
							long rom_id = (long)romRow["rom_id"];
							if (wantedRomIds.Contains(rom_id) == false)
								continue;

							string sha1 = (string)romRow["sha1"];

							command.Parameters["@sha1"].Value = sha1;
							command.Parameters["@rom_id"].Value = rom_id;
							command.ExecuteNonQuery();
						}

						transaction.Commit();
					}
					catch
					{
						transaction.Rollback();
						throw;
					}
					finally
					{
						connection.Close();
					}
				}
			}
			Console.WriteLine("...done");
		}

		public static Dictionary<string, string> HashLookupGetWeb()
		{
			string version = Tools.FetchTextCached("https://data.spludlow.co.uk/api/fbneo-sha1-lookup/latest.txt");

			if (version == null)
				throw new ApplicationException("Hash Lookup Get Web - Cant download version");

			string url = $"https://data.spludlow.co.uk/api/fbneo-sha1-lookup/{version}.zip";

			string zipCacheFilename = Path.Combine(Globals.CacheDirectory, Tools.ValidFileName(url));

			if (File.Exists(zipCacheFilename) == false)
			{
				Console.Write($"Dowbloading FBNeo SHA1 lookup: {zipCacheFilename} ...");
				Tools.Download(url, zipCacheFilename);
				Console.WriteLine("...done.");
			}

			var lookup = new Dictionary<string, string>();

			using (var zipFile = ZipFile.OpenRead(zipCacheFilename))
			{
				var entry = zipFile.Entries.Single();
				using (var reader = new StreamReader(entry.Open(), Encoding.UTF8))
				{
					string line;
					while ((line = reader.ReadLine()) != null)
					{
						int index = line.LastIndexOf("\t");
						string key = line.Substring(0, index);
						string sha1 = line.Substring(index + 1);

						if (sha1 != "")
							lookup.Add(key, sha1);
					}
				}
			}

			return lookup;
		}

		public static void HashLookupLearn(string importDirectory)
		{
			if (Globals.Core.Name != "fbneo")
				throw new ApplicationException("Learn is for fbneo only");

			string datafile_name = Path.GetFileName(importDirectory);

			var lookup = HashLookupGetDatabase();

			int set_count = 0;
			int got_count = 0;
			int not_count = 0;

			foreach (string zipFilename in Directory.GetFiles(importDirectory, "*.zip"))
			{
				var fileInfo = new FileInfo(zipFilename);
				if (fileInfo.Length == 0)
					continue;

				string machine_name = Path.GetFileNameWithoutExtension(zipFilename);

				using (var zipArchive = ZipFile.OpenRead(zipFilename))
				{
					foreach (var zipEntry in zipArchive.Entries)
					{
						byte[] data;
						using (var stream = zipEntry.Open())
						{
							using (var memoryStream = new MemoryStream())
							{
								stream.CopyTo(memoryStream);
								data = memoryStream.ToArray();
							}
						}

						string crc32 = Tools.CRC32Hex(data);
						string sha1 = Tools.SHA1Hex(data);

						string clone_name = null;
						if (zipEntry.FullName.Contains("/") == true)
							clone_name = Path.GetDirectoryName(zipEntry.FullName);

						string key = HashLookupMakeKey(datafile_name, clone_name ?? machine_name, zipEntry.Name, data.Length.ToString(), crc32);

						if (lookup.ContainsKey(key) == true)
						{
							if (String.IsNullOrEmpty(lookup[key]) == true)
							{
								lookup[key] = sha1;
								Console.WriteLine($"Learn\t{key}");
								++set_count;
							}
							else
							{
								if (lookup[key] != sha1)
									throw new ApplicationException($"Learn SHA1 mismatch {key}");

								++got_count;
							}
						}
						else
						{
							++not_count;
						}
					}
				}
			}

			Console.WriteLine($"Learn {datafile_name} SET:{set_count} GOT:{got_count} NOT:{not_count}");

			if (set_count > 0)
			{
				HashLookupUpdateDatabase(lookup);

				Globals.Core.AllSHA1(Globals.AllSHA1);
			}
				
			lookup = HashLookupGetDatabase();
			HashLookupReport(lookup, null, null);
		}

		public static void HashLookupSave()
		{
			if (Globals.Core.Name != "fbneo")
				throw new ApplicationException("Learn is for fbneo only");

			string targetDirectory = Path.Combine(Globals.TempDirectory, "fbneo-sha1-lookup");
			Directory.CreateDirectory(targetDirectory);

			var lookup = HashLookupGetDatabase();
			HashLookupReport(lookup, null, null);

			string filename = Path.Combine(targetDirectory, $"{Globals.Core.Version}.txt");
			string filenameZip = Path.Combine(targetDirectory, $"{Globals.Core.Version}.zip");

			File.Delete(filename);
			File.Delete(filenameZip);

			using (var writer = new StreamWriter(filename, false, Encoding.UTF8))
			{
				foreach (var pair in lookup)
					writer.WriteLine($"{pair.Key}\t{pair.Value}");
			}

			using (var zipFile = ZipFile.Open(filenameZip, ZipArchiveMode.Create))
				zipFile.CreateEntryFromFile(filename, Path.GetFileName(filename));

			File.WriteAllText(Path.Combine(targetDirectory, "latest.txt"), Globals.Core.Version, Encoding.ASCII);

			Console.WriteLine($"FBNeo SHA1 Lookup saved: {targetDirectory}");
		}

		public static void HashLookupFetch(string template, string directory)
		{
			if (Globals.Core.Name != "fbneo")
				throw new ApplicationException("Learn is for fbneo only");

			var lookup = HashLookupGetDatabase();
			HashLookupReport(lookup, template, directory);
		}

		private static Dictionary<string, string> HashLookupGetDatabase()
		{
			var lookup = new Dictionary<string, string>();

			using (SQLiteConnection connection = new SQLiteConnection(Globals.Core.ConnectionStrings[0]))
			{
				DataTable table = Database.ExecuteFill(connection, @"
					SELECT [datafile].[name], [machine].[name], [rom].[name], [rom].[size], [rom].[crc], [rom].[sha1]
					FROM [datafile] INNER JOIN [machine] ON [datafile].[datafile_id] = [machine].[datafile_id] INNER JOIN [rom] ON [machine].[machine_id] = [rom].[machine_id]
					WHERE ([rom].[crc] IS NOT NULL AND [rom].[merge] IS NULL)
					ORDER BY [datafile].[name], [machine].[name], [rom].[name];
				");

				foreach (DataRow row in table.Rows)
				{
					string key = HashLookupMakeKey((string)row[0], (string)row[1], (string)row[2], (string)row[3], (string)row[4]);
					if (lookup.ContainsKey(key) == false)
						lookup.Add(key, row.Field<string>(5) ?? "");
					//else
					//	Console.WriteLine($"Duplicate ROM in data: {key}");
				}
			}

			return lookup;
		}

		public static void HashLookupReport(Dictionary<string, string> lookup, string template, string directory)
		{
			var connection = new SQLiteConnection(Globals.Core.ConnectionStrings[0]);

			var gameDescriptionLookup = new Dictionary<string, string>();
			using (var adapter = new SQLiteDataAdapter("SELECT datafile.[name], machine.[name], machine.description FROM datafile " +
				"INNER JOIN machine ON datafile.datafile_id = machine.datafile_id ORDER BY datafile.[name], machine.[name];", connection))
			{
				var table = new DataTable();
				adapter.Fill(table);
				foreach (DataRow row in table.Rows)
					gameDescriptionLookup.Add($"{row[0]}\t{row[1]}", row.Field<string>(2));
			}

			HashSet<string> missing = new HashSet<string>();

			StringBuilder result = new StringBuilder();

			var systemCounts = new Dictionary<string, int[]>();

			foreach (var pair in lookup)
			{
				string[] parts = pair.Key.Split('\t');
				string system = parts[0];
				string machine = parts[1];

				if (systemCounts.ContainsKey(system) == false)
					systemCounts.Add(system, new int[] { 0, 0, 0 });

				systemCounts[system][1] += 1;

				if (String.IsNullOrEmpty(pair.Value) == true)
				{
					systemCounts[system][0] += 1;
					result.AppendLine(pair.Key + "\t" + gameDescriptionLookup[$"{system}\t{machine}"]);

					missing.Add($"{system}\t{machine}");
				}
			}

			Tools.PopText(result.ToString());

			result.Length = 0;

			if (template != null && missing.Count > 0)
			{
				var cloneLookup = new Dictionary<string, string>();
				using (var adapter = new SQLiteDataAdapter("SELECT datafile.name, machine.name, machine.cloneof FROM datafile INNER JOIN machine ON datafile.datafile_id = machine.datafile_id WHERE (machine.cloneof IS NOT NULL)", connection))
				{
					var table = new DataTable();
					adapter.Fill(table);
					foreach (DataRow row in table.Rows)
						cloneLookup.Add($"{row[0]}\t{row[1]}", (string)row[2]);
				}

				foreach (var part in missing)
				{
					string[] parts = part.Split('\t');
					string system = parts[0];
					string machine = parts[1];

					string key = $"{system}\t{machine}";

					if (UtilLolsDownload(machine, system, template, directory) == false)
					{
						if (cloneLookup.ContainsKey(key) == true)
						{
							string parent = cloneLookup[key];

							if (UtilLolsDownload(parent, system, template, directory) == true)
							{
								string filenameParent = Path.Combine(directory, system, parent + ".zip");
								string filename = Path.Combine(directory, system, machine + ".zip");

								File.Delete(filename);
								File.Copy(filenameParent, filename);

								result.AppendLine($"{key}\t{parent}");
							}
						}
					}
					else
					{
						result.AppendLine(key);
					}
				}
			}

			if (result.Length > 0)
				Tools.PopText(result.ToString());

			result.Length = 0;

			foreach (var pair in systemCounts)
				pair.Value[2] = (int)Math.Floor(((decimal)(pair.Value[1] - pair.Value[0]) / pair.Value[1]) * 100.0M);

			foreach (var pair in systemCounts.OrderBy(p => p.Key))
				result.AppendLine($"{pair.Key}\t{(pair.Value[0] == 0 ? "" : pair.Value[0].ToString())}\t{pair.Value[1]}\t{pair.Value[2]}");

			Tools.PopText(result.ToString());
		}

		public static void UtilGetSystemsFromGit()
		{
			string main = Tools.FetchTextCached("https://raw.githubusercontent.com/finalburnneo/FBNeo/refs/heads/master/src/burner/win32/main.cpp");

			string look = "if (_tcscmp(szName, _T(\"-listinfo";

			List<string> list = new List<string>();

			using (var reader = new StringReader(main))
			{
				string line;
				while ((line = reader.ReadLine()) != null)
				{
					line = line.Trim();
					if (line.StartsWith(look) == false)
						continue;

					line = line.Substring(look.Length);
					line = line.Substring(0, line.IndexOf('"'));

					if (line.Length == 0)
						line = "arcadeonly";

					if (line.EndsWith("only") == false)
						continue;

					line = line.Substring(0, line.Length - 4);

					Console.WriteLine(line);

					list.Add(line);
				}
			}

			list.Sort();

			Tools.PopText(list);
		}

		public static bool UtilLolsDownload(string game, string system, string urlTemplate, string directory)
		{
			TimeSpan cachePeriod = TimeSpan.FromHours(2);

			string filename = Path.Combine(directory, system, game + ".zip");

			if (system == "atari2600")
				system = "a2600";

			string url = urlTemplate.Replace("@system", system).Replace("@game", game);

			Directory.CreateDirectory(Path.GetDirectoryName(filename));

			if (File.Exists(filename) == false || (DateTime.Now - File.GetLastWriteTime(filename) > cachePeriod))
			{
				File.Delete(filename);

				string filename7zip = filename + ".7z";

				File.Delete(filename7zip);
				Tools.Download(url, filename7zip);

				using (TempDirectory tempDir = new TempDirectory())
				{
					try
					{
						Tools.ExtractToDirectory7Zip(filename7zip, tempDir.Path);
						ZipFile.CreateFromDirectory(tempDir.Path, filename);
					}
					catch (ApplicationException)
					{
						File.WriteAllBytes(filename, new byte[0]);
					}
				}

				File.Delete(filename7zip);
			}

			FileInfo info = new FileInfo(filename);
			return info.Length > 0;
		}
 
	}
}
