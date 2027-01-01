using UnityEngine;
using TMPro;

public class CoinCollectedUI : MonoBehaviour
{
    [SerializeField] private TMP_Text scoreText;
    private int score;
    private int lives = 3;
    private int length = 1;
    private int burstChargePercent = 100;
    private bool burstActive;

    private void Awake()
    {
        if (scoreText == null)
            scoreText = GetComponent<TMP_Text>();

        ConfigureText();
        UpdateScoreText();
    }

    private void ConfigureText()
    {
        if (scoreText == null)
            return;

        RectTransform rect = scoreText.rectTransform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(24f, -24f);
        rect.sizeDelta = new Vector2(560f, 110f);

        scoreText.fontSize = 27f;
        scoreText.alignment = TextAlignmentOptions.TopLeft;
        scoreText.textWrappingMode = TextWrappingModes.Normal;
    }

    public void AddCoin()
    {
        score++;
        UpdateScoreText();
    }

    private void UpdateScoreText()
    {
        if (scoreText != null)
            scoreText.text = $"APPLES {score}   LIVES {lives}   LENGTH {length}\n{GetBurstLabel()}";
    }

    public void SetLives(int remainingLives)
    {
        lives = Mathf.Max(0, remainingLives);
        UpdateScoreText();
    }

    public void SetLength(int currentLength)
    {
        length = Mathf.Max(1, currentLength);
        UpdateScoreText();
    }

    public void SetBoostState(bool isActive, float charge)
    {
        int nextPercent = Mathf.RoundToInt(Mathf.Clamp01(charge) * 100f);
        if (burstActive == isActive && burstChargePercent == nextPercent)
            return;

        burstActive = isActive;
        burstChargePercent = nextPercent;
        UpdateScoreText();
    }

    private string GetBurstLabel()
    {
        if (burstActive)
            return "<color=#FFD77A>BURST ACTIVE</color>";
        if (burstChargePercent >= 100)
            return "<color=#7AF0B5>BURST READY  [SPACE]</color>";
        return $"<color=#A9C6C0>BURST RECHARGING  {burstChargePercent}%</color>";
    }
}
