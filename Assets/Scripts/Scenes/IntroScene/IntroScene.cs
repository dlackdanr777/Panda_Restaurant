using System.Collections;
using UnityEngine;
using UnityEngine.Video;

public class IntroScene : MonoBehaviour
{
    [SerializeField] private IntroSceneCanvas _introSceneCanvas;
    [SerializeField] private Animator _animator;
#if PANDA_QA_PLAYER && !UNITY_EDITOR
    internal bool QaInitializationComplete { get; private set; }
    internal bool QaTransitionRequested { get; private set; }
    internal int QaSkipInvocationCount { get; private set; }
    internal System.Action<string> QaTransitionObserved;
    private bool qaAutomatedSkip;

    internal bool QaTrySkipIntroVideo()
    {
        if (!QaInitializationComplete || QaTransitionRequested || !isActiveAndEnabled) return false;
        qaAutomatedSkip = true;
        QaSkipInvocationCount++;
        SkipIntroVideo();
        return QaTransitionRequested;
    }

    private void QaRecordTransition(string source)
    {
        QaTransitionRequested = true;
        try { QaTransitionObserved?.Invoke(source); }
        catch (System.Exception) { Debug.LogWarning("AP01_INTRO_OBSERVATION_INCOMPLETE"); }
    }
#endif

    private void Start()
    {
        _introSceneCanvas.Init(this);
        StartCoroutine(LoadNextScene());
#if PANDA_QA_PLAYER && !UNITY_EDITOR
        QaInitializationComplete = true;
#endif
    }

    public void SkipIntroVideo()
    {
#if PANDA_QA_PLAYER && !UNITY_EDITOR
        if (!QaInitializationComplete || QaTransitionRequested) return;
        QaRecordTransition(qaAutomatedSkip ? "QA_SKIP" : "INPUT_SKIP");
#endif
        StopAllCoroutines();
        LoadingSceneManager.LoadScene("Stage1");
    }

    private IEnumerator LoadNextScene()
    {
        yield return new WaitForSeconds(1f);
yield return new WaitUntil(() =>
    _animator.GetCurrentAnimatorStateInfo(0).IsName("FirstIntro") &&
    _animator.GetCurrentAnimatorStateInfo(0).normalizedTime >= 1f);
        yield return new WaitForSeconds(1f);
#if PANDA_QA_PLAYER && !UNITY_EDITOR
        if (QaTransitionRequested) yield break;
        QaRecordTransition("NATURAL");
#endif
        LoadingSceneManager.LoadScene("Stage1");
    }
}
