using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class BinScoreZone : MonoBehaviour
{
    [Header("Scoring & Win/Lose")]
    public int pointsPerBasket = 1;
    public int penaltyPerSpottedPaper = 5;
    public int winScore = 30;
    public int loseScore = -20;
    public int startingScore = 0;

    [Header("Paper Cleanup")]
    public bool destroyPaperOnScore = true;
    public float destroyDelay = 0.05f;

    [Header("UI")]
    public TMP_Text scoreText;
    public string scorePrefix = "Score: ";
    public TMP_Text statusText;
    public string winMessage = "YOU WIN!";

    [Header("Lose Screen UI")]
    public GameObject losePanel;
    public TMP_Text loseTitleText;
    public string loseMessage = "YOU LOSE";
    public Button playAgainButton;
    public bool pauseTimeOnLose = true;

    private readonly HashSet<GameObject> scoredPapers = new HashSet<GameObject>();

    public static int SharedScore { get; private set; }
    public bool GameEnded { get; private set; }

    private void Awake()
    {
        Time.timeScale = 1f;
        SharedScore = Mathf.Max(0, startingScore);
        GameEnded = false;

        if (statusText != null)
            statusText.text = "";

        if (losePanel != null)
            losePanel.SetActive(false);

        if (playAgainButton != null)
        {
            playAgainButton.onClick.RemoveAllListeners();
            playAgainButton.onClick.AddListener(PlayAgain);
        }

        RefreshAllUI();
    }

    private void OnDestroy()
    {
        if (pauseTimeOnLose)
            Time.timeScale = 1f;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (GameEnded || other == null) return;

        GameObject paperObj = FindTaggedPaperObject(other);
        if (paperObj == null || scoredPapers.Contains(paperObj)) return;

        scoredPapers.Add(paperObj);
        AddScore(pointsPerBasket);

        if (destroyPaperOnScore)
            Destroy(paperObj, destroyDelay);
    }

    private GameObject FindTaggedPaperObject(Collider other)
    {
        Transform current = other.transform;
        while (current != null)
        {
            if (current.CompareTag("Paper"))
            {
                Rigidbody rb = current.GetComponent<Rigidbody>();
                return rb != null ? rb.gameObject : current.gameObject;
            }
            current = current.parent;
        }

        if (other.attachedRigidbody != null && other.attachedRigidbody.CompareTag("Paper"))
            return other.attachedRigidbody.gameObject;

        return null;
    }

    public void AddScore(int delta)
    {
        if (GameEnded) return;
        SharedScore += delta;
        RefreshAllUI();
        CheckWinLose();
    }

    public void PenalizeStrayPaper()
    {
        if (GameEnded) return;
        SharedScore -= penaltyPerSpottedPaper;
        RefreshAllUI();
        CheckWinLose();
    }

    private void CheckWinLose()
    {
        if (SharedScore <= loseScore)
        {
            GameEnded = true;
            ShowLoseScreen();
        }
        else if (SharedScore >= winScore)
        {
            GameEnded = true;
            if (statusText != null)
                statusText.text = winMessage;
        }
    }

    private void ShowLoseScreen()
    {
        if (loseTitleText != null)
            loseTitleText.text = loseMessage;
        else if (statusText != null)
            statusText.text = loseMessage;

        if (losePanel != null)
            losePanel.SetActive(true);

        Canvas.ForceUpdateCanvases();

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (pauseTimeOnLose)
            Time.timeScale = 0f;
    }

    public static bool SkipIntroOnReload { get; set; }

    public void PlayAgain()
    {
        SkipIntroOnReload = true;
        Time.timeScale = 1f;
        Scene currentScene = SceneManager.GetActiveScene();
        SceneManager.LoadScene(currentScene.buildIndex);
    }
    private void RefreshAllUI()
    {
        BinScoreZone[] zones = FindObjectsByType<BinScoreZone>(FindObjectsSortMode.None);
        for (int i = 0; i < zones.Length; i++)
        {
            if (zones[i].scoreText != null)
                zones[i].scoreText.text = $"{zones[i].scorePrefix}{SharedScore}";
        }
    }
}