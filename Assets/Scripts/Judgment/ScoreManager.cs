namespace Judgment
{
    public static class ScoreManager
    {
        public static int GetScore(JudgmentResult result, int combo, float perfectAcc)
        {
            switch (result)
            {
                case JudgmentResult.Perfect:
                    return (int)(1000000f / combo * perfectAcc);
                case JudgmentResult.Great:
                    // 本家的 Just 是 70%，不是 90% —— 和
                    // StatsManager.GetScoreWeight 那張表保持一致。
                    return (int)(700000f / combo * perfectAcc);
                case JudgmentResult.Good:
                    return (int)(500000f / combo * perfectAcc);
                default:
                    return 0;
            }
        }
    }
}
