using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;


public class InGameMenuManager : MonoBehaviour
{ 
    // Online the game cannot stop (the other PC keeps playing), so the pause menu does not set
    // Time.timeScale = 0: this flag says the menu is open and the local player ignores its input.
    public static bool IsPaused { get; private set; }

    // PANELS
    public UIPanel pausePanel;
    public UIPanel optionsPanel;
    public UIPanel soundPanel;
    public UIPanel graphicsPanel;
    public UIPanel customizationPanel;
    public UIPanel confirmRestartPanel;

    public GameObject overlayPanel;
    public PlayerCustomizer playerCustomizer1;
    public PlayerCustomizer playerCustomizer2;
    UIPanel current;

    //MUSIC
    float pendingMusicVolume = 1f;
    float pendingSFXVolume = 1f;
    [SerializeField] float defaultMusic = 1f;
    [SerializeField] float defaultSFX = 1f;

    [SerializeField] UnityEngine.UI.Slider musicSlider;
    [SerializeField] UnityEngine.UI.Slider sfxSlider;

    //GRAPHICS
    [SerializeField] UnityEngine.UI.Toggle fullscreenToggle;
    [SerializeField] UnityEngine.UI.Slider brightnessSlider;
    bool pendingFullscreen;
    float pendingBrightness = 1f;

    [SerializeField] float defaultBrightness = 1f;
    [SerializeField] CanvasGroup brightnessOverlay;

    [Header("Resume Button")]
    [SerializeField] Button resumeButton;

    bool isTransitioning = false;
    void Start()
    {
        //AUDIO
        overlayPanel.SetActive(false);
        pendingMusicVolume = PlayerPrefs.GetFloat("MusicVol", 1f);
        pendingSFXVolume = PlayerPrefs.GetFloat("SFXVol", 1f);

        musicSlider.value = pendingMusicVolume;
        sfxSlider.value = pendingSFXVolume;

        MusicManager.Instance.SetMusicVolume(1);
        SFXManager.SetSFXVolume(1);

        // GRAPHICS
        pendingFullscreen = PlayerPrefs.GetInt("Fullscreen", 1) == 1;
        pendingBrightness = PlayerPrefs.GetFloat("Brightness", defaultBrightness);

        fullscreenToggle.isOn = pendingFullscreen;

        brightnessSlider.value = pendingBrightness;

        ApplyGraphicsSettings();
    }

    public bool TogglePause()
    {
        if (isTransitioning) return false;

        if (IsPaused)
            {
                resumeButton.Select();
                Resume();
                return false;
            }
            else
            {
                Pause();
                return true;
            }
    }
    // PAUSE
    public void Pause()
    {
        if (isTransitioning) return;

        IsPaused = true;
        if (!NetSession.IsOnline) Time.timeScale = 0;
        overlayPanel.SetActive(true);
        pausePanel.Show();
        current = pausePanel;
    }

    public void Resume()
    {
        IsPaused = false;
        Time.timeScale = 1;

        pausePanel.Hide();
        optionsPanel.Hide();
        soundPanel.Hide();
        graphicsPanel.Hide();
        customizationPanel.Hide();
        confirmRestartPanel.Hide();

        overlayPanel.SetActive(false);
        current = null;
    }


    // OPTIONS
    public void ShowOptions()
    {
        if (current != null)
            current.Hide();

        optionsPanel.Show();
        current = optionsPanel;
    }

    public void ShowPause()
    {
        if (current != null)
            current.Hide();
        pausePanel.Show();
        current = pausePanel;
    }

    // SOUND / GRAPHICS
    public void ShowSound()
    {
        if (current != null)
            current.Hide();

        soundPanel.Show();
        current = soundPanel;
    }

    public void ShowGraphics()
    {
        if (current != null)
            current.Hide();

        graphicsPanel.Show();
        current = graphicsPanel;
    }
    public void ShowRestartConfirm()
    {
        if (current != null)
            current.Hide();

        confirmRestartPanel.Show();
        current = confirmRestartPanel;
    }

    public void ShowCustomitzation()
    {
        if (current != null)
            current.Hide();

        customizationPanel.Show();
        current = customizationPanel;
    }

    // SCENES
    public void LoadMainMenu(string scene)
    {
        isTransitioning = true;
        IsPaused = false;
        Time.timeScale = 1;
        overlayPanel.SetActive(false);
        SceneTransitionManager.Instance.LoadScene(scene);
    }
    public void ConfirmRestart()
    {
        isTransitioning = true;
        IsPaused = false;
        Time.timeScale = 1;

        pausePanel.Hide();
        confirmRestartPanel.Hide();
        overlayPanel.SetActive(false);

        SceneTransitionManager.Instance.ReloadCurrentScene();
    }
    public void SelectMaterial(int index)
    {
        if (playerCustomizer1 != null)
        {
            playerCustomizer1.SetMaterial(index);
        }
        if (playerCustomizer2 != null)
        {
            playerCustomizer2.SetMaterial(index);
        }
    }
    public void ApplySoundSettings()
    {
        MusicManager.Instance.SetMusicVolume(pendingMusicVolume);
        SFXManager.SetSFXVolume(pendingSFXVolume);

        PlayerPrefs.SetFloat("MusicVol", pendingMusicVolume);
        PlayerPrefs.SetFloat("SFXVol", pendingSFXVolume);
    }
    public void ResetSoundSettings()
    {
        pendingMusicVolume = defaultMusic;
        pendingSFXVolume = defaultSFX;

        musicSlider.value = defaultMusic;
        sfxSlider.value = defaultSFX;

        MusicManager.Instance.SetMusicVolume(defaultMusic);
        SFXManager.SetSFXVolume(defaultSFX);

        PlayerPrefs.SetFloat("MusicVol", defaultMusic);
        PlayerPrefs.SetFloat("SFXVol", defaultSFX);
    }
    public void OnMusicSlider(float value)
    {
        pendingMusicVolume = value;
        MusicManager.Instance.SetMusicVolume(pendingMusicVolume); // Cambia volumen al instante
    }

    public void OnSFXSlider(float value)
    {
        pendingSFXVolume = value;   
        SFXManager.SetSFXVolume(pendingSFXVolume);
    }


    public void OnFullscreenToggle(bool value)
    {
        pendingFullscreen = value;
    }

    public void OnBrightnessSlider(float value)
    {
        pendingBrightness = value;
        UpdateBrightnessOverlay(value); // Usamos una función común
    }

    public void ApplyGraphicsSettings()
    {
        PlayerPrefs.SetFloat("Brightness", pendingBrightness);
        PlayerPrefs.SetInt("Fullscreen", pendingFullscreen ? 1 : 0);
        PlayerPrefs.Save();

        Screen.fullScreen = pendingFullscreen;
        UpdateBrightnessOverlay(pendingBrightness);

        Debug.Log("Gráficos Aplicados. Brillo: " + pendingBrightness);
    }

    // Creamos esta función para que el cálculo sea SIEMPRE el mismo
    private void UpdateBrightnessOverlay(float value)
    {
        if (brightnessOverlay != null)
        {
            float targetAlpha = 1f - value;
            brightnessOverlay.alpha = Mathf.Clamp(targetAlpha, 0f, 0.8f);
        }
    }


    public void ResetGraphicsSettings()
    {
        pendingFullscreen = true;
        pendingBrightness = defaultBrightness;

        fullscreenToggle.isOn = true;
        brightnessSlider.value = defaultBrightness;

        ApplyGraphicsSettings();
    }


    // A new level starts unpaused.
    void OnDestroy() { IsPaused = false; }
}
