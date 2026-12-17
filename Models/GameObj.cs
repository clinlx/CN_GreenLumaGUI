using CN_GreenLumaGUI.Messages;
using CN_GreenLumaGUI.tools;
using CN_GreenLumaGUI.ViewModels;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Newtonsoft.Json;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Linq;

namespace CN_GreenLumaGUI.Models
{
	public class GameObj : ObservableObject
	{
		public GameObj(string gameNameInput, long gameIdInput, bool? isSelectedInput, ObservableCollection<DlcObj> dlcsListInput)
		{
			//属性
			gameName = gameNameInput;
			gameId = gameIdInput;
			isSelected = false;
			IsSelected = isSelectedInput ?? false;
			dlcsList = new();
			DlcsList = dlcsListInput;
			OnPropertyChanged(nameof(GameText));
			RefreshGameCmd = new RelayCommand(RefreshGameDlcs);
			DeleteGameCmd = new RelayCommand(DeleteGame);
			EditGameCmd = new RelayCommand(EditGame);

			WeakReferenceMessenger.Default.Register<ConfigChangedMessage>(this, (r, m) =>
			{
				if (m.kind == "DarkMode")
				{
					OnPropertyChanged(nameof(GameBarColor));
					OnPropertyChanged(nameof(SpacewarAccentColor));
				}
				else if (m.kind == nameof(DataSystem.LanguageCode))
				{
					OnPropertyChanged(nameof(GameText));
				}
				else if (m.kind == nameof(DataSystem.UseFamilyPatch))
				{
					OnPropertyChanged(nameof(IsFamilyPatchEnabled));
				}
			});
			WeakReferenceMessenger.Default.Register<ExpandedStateChangedMessage>(this, (r, m) =>
			{
				IsExpanded = m.isExpanded;
			});
		}
		//辅助数值
		private int checkNum = 0;
		public void UpdateCheckNum()
		{
			checkNum = DlcsList.Count(x => x.IsSelected);
			OnPropertyChanged(nameof(SelectAll));
			OnPropertyChanged(nameof(GameBarColor));
			OnPropertyChanged(nameof(GameText));
			OnPropertyChanged(nameof(HasDlcs));
		}

		//Cmd
		private bool isRefreshing = false;
		[JsonIgnore]
		public RelayCommand RefreshGameCmd { get; set; }
		private async void RefreshGameDlcs()
		{
			if (isRefreshing) return;
			isRefreshing = true;
			bool result = await SteamWebData.Instance.AutoAddDlcsAsync(this);
			isRefreshing = false;
			if (result)
				ManagerViewModel.Inform("游戏DLC列表已刷新");
			else
				ManagerViewModel.Inform("刷新失败: 无法从Steam获取游戏DLC列表");
		}

		[JsonIgnore]
		public RelayCommand DeleteGameCmd { get; set; }
		private void DeleteGame()
		{
			DataSystem.Instance.RemoveGame(this);
			ManagerViewModel.Inform("已删除游戏: " + gameName);
		}
		[JsonIgnore]
		public RelayCommand EditGameCmd { get; set; }
		private void EditGame()
		{
			WeakReferenceMessenger.Default.Send(new AppItemEditMessage(this));
			WeakReferenceMessenger.Default.Send(new SwitchPageMessage(2));
		}
		//Binding
		private string gameName;
		public string GameName
		{
			get
			{
				return gameName;
			}
			set
			{
				gameName = value;
				OnPropertyChanged();
			}
		}
		private long gameId;
		public long GameId
		{
			get
			{
				return gameId;
			}
			set
			{
				gameId = value;
				OnPropertyChanged(nameof(GameText));
			}
		}
		private bool isSelected;
		private bool useSpacewar;
		private bool useFamilyPatchDlc;
		private bool useRealAppId;
		[JsonIgnore]
		public bool IsFamilyPatchEnabled => DataSystem.Instance.UseFamilyPatch;
		[JsonIgnore]
		public string SpacewarAccentColor => DataSystem.Instance.DarkMode ? "#B2DFDB" : "#00796B";
		[JsonIgnore]
		public bool HasDlcs => DlcsList.Count > 0;
		/// <summary>Use the family patch's Spacewar fallback for this game.</summary>
		public bool UseSpacewar
		{
			get => useSpacewar;
			set
			{
				if (useSpacewar == value) return;
				useSpacewar = value;
				OnPropertyChanged();
				DataSystem.Instance.SaveData();
			}
		}
		/// <summary>Unlock this game's DLC through the FamilyPatch launch flag.</summary>
		public bool UseFamilyPatchDlc
		{
			get => useFamilyPatchDlc;
			set
			{
				if (useFamilyPatchDlc == value) return;
				useFamilyPatchDlc = value;
				OnPropertyChanged();
				DataSystem.Instance.SaveData();
			}
		}
		/// <summary>Keep the game's own AppID visible while using Spacewar networking.</summary>
		public bool UseRealAppId
		{
			get => useRealAppId;
			set
			{
				if (useRealAppId == value) return;
				useRealAppId = value;
				OnPropertyChanged();
				DataSystem.Instance.SaveData();
			}
		}
		public bool IsSelected
		{
			get
			{
				return isSelected;
			}
			set
			{
				if (isSelected != value)
				{
					isSelected = value;
					if (value)
					{
						DataSystem.Instance.CheckedNumInc(GameId);
					}
					else
					{
						DataSystem.Instance.CheckedNumDec(GameId);
					}
					DataSystem.Instance.CheckDepotUnlockItem(GameId);
				}
				OnPropertyChanged();
				OnPropertyChanged(nameof(SelectAll));
				OnPropertyChanged(nameof(GameBarColor));
			}
		}
		[JsonIgnore]
		public bool? SelectAll
		{
			get
			{
				if (checkNum == 0) return false;
				if (checkNum == dlcsList.Count) return true;
				return null;
			}
			set
			{
				bool? newValue = value;
				if (newValue != null)
					foreach (var dlc in dlcsList)
					{
						dlc.IsSelected = (bool)newValue;
					}
				//DlcsList = new ObservableCollection<DlcObj>(dlcsList);
			}
		}
		private bool isExpanded;
		[JsonIgnore]
		public bool IsExpanded
		{
			get
			{
				return isExpanded;
			}
			set
			{
				isExpanded = value;
				OnPropertyChanged();
			}
		}

		[JsonIgnore]
		public string GameBarColor
		{
			get
			{
				if (checkNum + (IsSelected ? 1 : 0) > 0)
					return DataSystem.Instance.DarkMode ? "#AAAAAA" : "#FFFFFF";
				return DataSystem.Instance.DarkMode ? "#777777" : "#EEEEEE";
			}
		}
		[JsonIgnore]
		public string GameText
		{
			get
			{
				var appIdLine = string.Format(LocalizationService.GetString("GameList_GameAppIdFormat"), gameId);
				var dlcCount = DlcsList?.Count ?? 0;
				string dlcLine = dlcCount <= 0
					? LocalizationService.GetString("GameList_DlcListEmpty")
					: string.Format(LocalizationService.GetString("GameList_DlcListCountFormat"), dlcCount);

				return $"{appIdLine}\n{dlcLine}";
			}
		}

		private ObservableCollection<DlcObj> dlcsList;

		public ObservableCollection<DlcObj> DlcsList
		{
			get { return dlcsList; }
			set
			{
				if (dlcsList != null)
				{
					dlcsList.CollectionChanged -= DlcsList_CollectionChanged;
				}

				dlcsList = value ?? new ObservableCollection<DlcObj>();
				dlcsList.CollectionChanged += DlcsList_CollectionChanged;

				OnPropertyChanged(nameof(GameText));
				OnPropertyChanged();
				UpdateCheckNum();
				WeakReferenceMessenger.Default.Send(new GameListChangedMessage(GameId));
			}
		}

		private void DlcsList_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
		{
			UpdateCheckNum();
			WeakReferenceMessenger.Default.Send(new GameListChangedMessage(GameId));
		}

		public override string ToString()
		{
			return $"{GameName} ({GameId})";
		}
	}
}
