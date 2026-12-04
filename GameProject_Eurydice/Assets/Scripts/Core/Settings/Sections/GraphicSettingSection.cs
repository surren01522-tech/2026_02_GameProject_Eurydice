using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class GraphicSettingSection : SettingSection
{
    [Serializable]
    private struct ScreenModeOption
    {
        public string name;
        public FullScreenMode mode;

        public ScreenModeOption(string name, FullScreenMode mode)
        {
            this.name = name;
            this.mode = mode;
        }
    }

    [Serializable]
    private struct ResOption
    {
        public int width;
        public int height;

        public ResOption(int width, int height)
        {
            this.width = width;
            this.height = height;
        }
    }

    [SerializeField] private SettingSelectorControl resSelector;
    [SerializeField] private SettingSelectorControl screenModeSelector;
    [SerializeField] private SettingSelectorControl qualitySelector;
    [SerializeField] private SettingSelectorControl vsyncSelector;
    [SerializeField] private SettingSelectorControl fpsSelector;
    [SerializeField] private Button applyButton;
    [SerializeField] private GameObject pendingIndicator;

    private static readonly ScreenModeOption[] ScreenModes = new ScreenModeOption[]
    {
        new ScreenModeOption("Borderless Window", FullScreenMode.FullScreenWindow),
        new ScreenModeOption("Fullscreen", FullScreenMode.ExclusiveFullScreen),
        new ScreenModeOption("Windowed", FullScreenMode.Windowed)
    };

    private static readonly int[] FpsLimits = new int[] { 30, 60, 120, 144, 240, -1 };

    private readonly List<ResOption> supportedResolutions = new List<ResOption>();
    private SettingManager settingManager;
    private bool isInitialized;
    private bool hasPendingChanges;

    public override void Init(SettingManager manager)
    {
        settingManager = manager;
        var settings = manager.CurrentSettings;

        InitResolutionSelector(settings);
        InitScreenModeSelector(settings);
        InitQualitySelector(settings);
        InitVSyncSelector(settings);
        InitFpsSelector(settings);

        if (applyButton != null)
        {
            applyButton.onClick.AddListener(ApplyPending);
            UIButtonTween.Bind(applyButton);
        }

        isInitialized = true;
        SetPending(false);
    }

    private void OnEnable()
    {
        if (isInitialized && settingManager != null)
        {
            SyncFromSettings(settingManager.CurrentSettings);
        }
    }

    private void Update()
    {
        if (!hasPendingChanges || Keyboard.current == null) return;

        if (Keyboard.current.enterKey.wasPressedThisFrame || Keyboard.current.numpadEnterKey.wasPressedThisFrame)
        {
            ApplyPending();
        }
    }

    /// <summary>
    /// 변경 대기 중인 그래픽 옵션을 일괄 적용합니다.
    /// </summary>
    public void ApplyPending()
    {
        if (!hasPendingChanges || settingManager == null) return;

        var s = settingManager.CurrentSettings;
        int width = s.resolutionWidth;
        int height = s.resolutionHeight;
        if (resSelector != null && resSelector.CurrentIndex >= 0 && resSelector.CurrentIndex < supportedResolutions.Count)
        {
            var res = supportedResolutions[resSelector.CurrentIndex];
            width = res.width;
            height = res.height;
        }

        FullScreenMode mode = s.fullScreenMode;
        if (screenModeSelector != null && screenModeSelector.CurrentIndex >= 0 && screenModeSelector.CurrentIndex < ScreenModes.Length)
        {
            mode = ScreenModes[screenModeSelector.CurrentIndex].mode;
        }

        int quality = qualitySelector != null ? qualitySelector.CurrentIndex : s.qualityLevel;
        int vsync = vsyncSelector != null ? vsyncSelector.CurrentIndex : s.vSyncCount;

        int fps = s.targetFrameRate;
        if (fpsSelector != null && fpsSelector.CurrentIndex >= 0 && fpsSelector.CurrentIndex < FpsLimits.Length)
        {
            fps = FpsLimits[fpsSelector.CurrentIndex];
        }

        settingManager.SetGraphics(width, height, mode, quality, vsync, fps);
        SetPending(false);

        if (AudioManager.Instance != null)
        {
            AudioManager.Instance.PlaySubmit();
        }
    }

    private void SyncFromSettings(GameSettingsData settings)
    {
        if (resSelector != null)
        {
            int idx = supportedResolutions.FindIndex(r => r.width == settings.resolutionWidth && r.height == settings.resolutionHeight);
            resSelector.SetIndex(idx >= 0 ? idx : 0, notify: false);
        }

        if (screenModeSelector != null)
        {
            int idx = Array.FindIndex(ScreenModes, m => m.mode == settings.fullScreenMode);
            screenModeSelector.SetIndex(idx >= 0 ? idx : 0, notify: false);
        }

        if (qualitySelector != null)
        {
            qualitySelector.SetIndex(Mathf.Clamp(settings.qualityLevel, 0, QualitySettings.names.Length - 1), notify: false);
        }

        if (vsyncSelector != null)
        {
            vsyncSelector.SetIndex(settings.vSyncCount > 0 ? 1 : 0, notify: false);
        }

        if (fpsSelector != null)
        {
            int idx = Array.IndexOf(FpsLimits, settings.targetFrameRate);
            fpsSelector.SetIndex(idx >= 0 ? idx : 1, notify: false);
        }

        SetPending(false);
    }

    private void BindSelector(SettingSelectorControl selector)
    {
        selector.SetIgnoreSubmit(true);
        selector.onIndexChanged += _ => SetPending(true);
    }

    private void SetPending(bool pending)
    {
        hasPendingChanges = pending;
        if (applyButton != null) applyButton.interactable = pending;
        if (pendingIndicator != null) pendingIndicator.SetActive(pending);
    }

    private void InitResolutionSelector(GameSettingsData settings)
    {
        if (resSelector == null) return;

        supportedResolutions.Clear();
        var addedSet = new HashSet<string>();
        var resTextList = new List<string>();

        foreach (var r in Screen.resolutions)
        {
            if (r.width < 1024 || r.height < 600) continue;

            string key = r.width + "x" + r.height;
            if (addedSet.Add(key))
            {
                supportedResolutions.Add(new ResOption(r.width, r.height));
            }
        }

        if (supportedResolutions.Count == 0)
        {
            supportedResolutions.Add(new ResOption(1920, 1080));
            supportedResolutions.Add(new ResOption(1280, 720));
        }

        int selectedIndex = 0;
        for (int i = 0; i < supportedResolutions.Count; i++)
        {
            var res = supportedResolutions[i];
            resTextList.Add(res.width + " x " + res.height);

            if (res.width == settings.resolutionWidth && res.height == settings.resolutionHeight)
            {
                selectedIndex = i;
            }
        }

        resSelector.Init(resTextList, selectedIndex);
        BindSelector(resSelector);
    }

    private void InitScreenModeSelector(GameSettingsData settings)
    {
        if (screenModeSelector == null) return;

        var modeNames = new List<string>();
        int selectedIndex = 0;

        for (int i = 0; i < ScreenModes.Length; i++)
        {
            modeNames.Add(ScreenModes[i].name);
            if (ScreenModes[i].mode == settings.fullScreenMode)
            {
                selectedIndex = i;
            }
        }

        screenModeSelector.Init(modeNames, selectedIndex);
        BindSelector(screenModeSelector);
    }

    private void InitQualitySelector(GameSettingsData settings)
    {
        if (qualitySelector == null) return;

        var qualityNames = new List<string>(QualitySettings.names);
        int currentLevel = Mathf.Clamp(settings.qualityLevel, 0, qualityNames.Count - 1);

        qualitySelector.Init(qualityNames, currentLevel);
        BindSelector(qualitySelector);
    }

    private void InitVSyncSelector(GameSettingsData settings)
    {
        if (vsyncSelector == null) return;

        var options = new List<string>() { "Off", "On" };
        int selectedIndex = settings.vSyncCount > 0 ? 1 : 0;

        vsyncSelector.Init(options, selectedIndex);
        BindSelector(vsyncSelector);
    }

    private void InitFpsSelector(GameSettingsData settings)
    {
        if (fpsSelector == null) return;

        var fpsOptions = new List<string>();
        int selectedIndex = 1;

        for (int i = 0; i < FpsLimits.Length; i++)
        {
            int limit = FpsLimits[i];
            fpsOptions.Add(limit < 0 ? "Unlimited" : limit.ToString());

            if (limit == settings.targetFrameRate)
            {
                selectedIndex = i;
            }
        }

        fpsSelector.Init(fpsOptions, selectedIndex);
        BindSelector(fpsSelector);
    }
}
