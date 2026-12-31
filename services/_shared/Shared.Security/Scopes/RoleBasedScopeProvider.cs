namespace Shared.Security.Scopes;

public static class RoleBasedScopeProvider 
{
    public static readonly Dictionary<string, string[]> CustomRoleOptions = new(StringComparer.OrdinalIgnoreCase) {
        ["ADMIN"]  =
        [
            UserScope.UserReadAny,
            CourseScope.CourseRead, CourseScope.CourseEnroll, CourseScope.CourseComplete, CourseScope.CourseManage,
            ExamScope.ExamRead,   ExamScope.ExamManage,
            AttemptScope.AttemptStart, AttemptScope.AttemptSubmit, AttemptScope.AttemptReadOwn, AttemptScope.AttemptReadAny, AttemptScope.AttemptReview,
            VocabScope.VocabRead,  VocabScope.VocabManage,
            WritingScope.WritingCreate, WritingScope.WritingViewAny, WritingScope.WritingViewOwn, WritingScope.WritingStart,
            SpeakingScope.SpeakingCreate, SpeakingScope.SpeakingViewAny, SpeakingScope.SpeakingViewOwn, SpeakingScope.SpeakingStart
        ],
        ["USER"]   =
        [
            CourseScope.CourseRead, CourseScope.CourseEnroll, CourseScope.CourseComplete,
            ExamScope.ExamRead, AttemptScope.AttemptStart, AttemptScope.AttemptSubmit, AttemptScope.AttemptReadOwn,
            VocabScope.VocabRead, WritingScope.WritingViewOwn, WritingScope.WritingStart,
            SpeakingScope.SpeakingViewOwn, SpeakingScope.SpeakingStart
        ],
        [Roles.Roles.ContentReviewer] =
        [
            CourseScope.CourseRead, CourseScope.CourseEnroll, CourseScope.CourseComplete,
            ExamScope.ExamRead, ExamScope.ExamManage,
            AttemptScope.AttemptStart, AttemptScope.AttemptSubmit, AttemptScope.AttemptReadOwn,
            VocabScope.VocabRead, WritingScope.WritingViewOwn, WritingScope.WritingStart,
            SpeakingScope.SpeakingViewOwn, SpeakingScope.SpeakingStart
        ]
    };
    
}
