using System;

// Display projection only. The canonical operation remains unchanged for admission, logging and retries.
public static class PandaBackendPresentation
{
    static readonly string[] Suffixes = { " 데이터 조회", " 데이터 확인", " 데이터 업데이트", " 데이터 삽입", " 차트 조회" };
    public static string Operation(string operation)
    {
        foreach (string suffix in Suffixes)
            if (operation != null && operation.EndsWith(suffix, StringComparison.Ordinal))
            {
                string source = "{0}" + suffix;
                return PandaEnglish.Format(PandaEnglish.SourceKey("backend.operation", source), source, operation.Substring(0, operation.Length - suffix.Length));
            }
        return PandaEnglish.SourceText("backend.operation", operation);
    }
    public static string Failure(string operation, string code, bool indeterminate, bool canRetry)
    {
        string key = indeterminate ? "backend.error.indeterminate" : canRetry ? "backend.error.retry" : "backend.error.failed";
        string source = indeterminate ? "{0}의 서버 처리 여부를 확인할 수 없습니다.\n오류 코드: {1}"
            : canRetry ? "{0}에 실패했습니다.\n다시 시도해 주세요.\n오류 코드: {1}" : "{0}에 실패했습니다.\n오류 코드: {1}";
        return PandaEnglish.Format(key, source, Operation(operation), code);
    }
    public static string Exception(string operation, string message, bool singleWrite)
        => PandaEnglish.Format(singleWrite ? "backend.error.exception.unknown" : "backend.error.exception",
            singleWrite ? "{0}의 서버 처리 여부를 확인할 수 없습니다." : "{0} 실행 중 오류가 발생했습니다: {1}", Operation(operation), message);
}
