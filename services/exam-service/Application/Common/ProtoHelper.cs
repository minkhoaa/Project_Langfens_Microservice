using System;
using System.Collections.Generic;
using System.Linq;
using Shared.Grpc.ExamInternal;

namespace exam_service.Application.Common;

public static class ProtoHelper
{
    public static InternalDeliveryExam MapToProto(Domains.Entities.Exam exam, bool showAnswers)
    {
        var proto = new InternalDeliveryExam
        {
            Id = exam.Id.ToString(),
            Category = exam.Category,
            DescriptionMd = exam.DescriptionMd ?? string.Empty,
            Level = exam.Level,
            Slug = exam.Slug,
            Title = exam.Title,
            DurationMin = exam.DurationMin,
            ImageUrl = exam.ImageUrl ?? string.Empty
        };

        foreach (var sec in exam.Sections.OrderBy(s => s.Idx))
        {
            var pSec = new InternalDeliverySection
            {
                Id = sec.Id.ToString(),
                InstructionsMd = sec.InstructionsMd ?? string.Empty,
                PassageMd = sec.PassageMd ?? string.Empty,
                AudioUrl = sec.AudioUrl ?? string.Empty,
                TranscriptMd = showAnswers ? sec.TranscriptMd ?? string.Empty : string.Empty,
                Idx = sec.Idx,
                Title = sec.Title ?? string.Empty
            };

            // Map QuestionGroups (questions are only inside groups now)
            var deliveryGroups = ExamDeliveryLayout.Groups(sec);
            if (deliveryGroups.Count > 0)
            {
                foreach (var grp in deliveryGroups)
                {
                    var pGrp = new InternalDeliveryQuestionGroup
                    {
                        Id = grp.Id.ToString(),
                        Idx = grp.Idx,
                        StartIdx = grp.StartIdx,
                        EndIdx = grp.EndIdx,
                        InstructionMd = grp.InstructionMd ?? string.Empty
                    };
                    
                    var groupQuestions = grp.Questions.OrderBy(q => q.Idx);
                    
                    foreach (var q in groupQuestions)
                    {
                        var pQ = MapQuestionToProto(q, showAnswers);
                        pGrp.Questions.Add(pQ);
                    }
                    
                    pSec.QuestionGroups.Add(pGrp);
                }
            }

            proto.Sections.Add(pSec);
        }
        PaperWideNormalizer.NormalizeInPlace(proto);

        return proto;
    }

    private static InternalDeliveryQuestion MapQuestionToProto(Domains.Entities.ExamQuestion q, bool showAnswers)
    {
        var pQ = new InternalDeliveryQuestion
        {
            Id = q.Id.ToString(),
            Idx = q.Idx,
            ExplanationMd = showAnswers ? q.ExplanationMd ?? string.Empty : string.Empty,
            Difficulty = q.Difficulty,
            PromptMd = q.PromptMd ?? string.Empty,
            ImageUrl = q.ImageUrl ?? string.Empty,
            Skill = q.Skill ?? string.Empty,
            Type = q.Type ?? string.Empty,
            KcTag = q.KcTag ?? string.Empty
        };

        if (q.WordList is { Count: > 0 })
            pQ.WordList.AddRange(q.WordList.Where(x => !string.IsNullOrWhiteSpace(x)));

        var flowChartNodes = BuildFlowChartNodes(q.OrderCorrects);
        if (flowChartNodes.Count > 0)
            pQ.FlowChartNodes.AddRange(flowChartNodes);

        foreach (var opt in q.Options.OrderBy(o => o.Idx))
        {
            var pOpt = new InternalDeliveryOption
            {
                Id = opt.Id.ToString(),
                Idx = opt.Idx,
                ContentMd = opt.ContentMd ?? string.Empty,
                ImageUrl = opt.ImageUrl ?? string.Empty,
                AltText = opt.AltText ?? string.Empty
            };
            if (showAnswers) pOpt.IsCorrect = opt.IsCorrect;
            pQ.Options.Add(pOpt);
        }
        
        if (showAnswers)
        {
            var textMap = q.BlankAcceptTexts ?? new Dictionary<string, string[]?>();
            var regexMap = q.BlankAcceptRegex ?? new Dictionary<string, string[]?>();
            foreach (var blank in textMap.Keys.Union(regexMap.Keys, StringComparer.OrdinalIgnoreCase))
            {
                var accept = new InternalCompletionAccept { BlankId = blank };
                if (textMap.TryGetValue(blank, out var texts) && texts is { Length: > 0 })
                    accept.AcceptedTexts.AddRange(texts);
                if (regexMap.TryGetValue(blank, out var regs) && regs is { Length: > 0 })
                    accept.AcceptedRegex.AddRange(regs);
                if (accept.AcceptedTexts.Count > 0 || accept.AcceptedRegex.Count > 0)
                    pQ.CompletionAccepts.Add(accept);
            }

            foreach (var pair in q.MatchPairs ?? new Dictionary<string, string[]?>())
            {
                if (string.IsNullOrWhiteSpace(pair.Key) || pair.Value is not { Length: > 0 }) continue;
                var mp = new InternalMatchPair { PromptKey = pair.Key };
                mp.AcceptedValues.AddRange(pair.Value.Where(v => v is not null)!);
                pQ.MatchPairs.Add(mp);
            }

            if (q.OrderCorrects is { Count: > 0 })
                pQ.OrderCorrects.AddRange(q.OrderCorrects.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (q.ShortAnswerAcceptTexts is { Count: > 0 })
                pQ.ShortAnswerAcceptTexts.AddRange(q.ShortAnswerAcceptTexts.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (q.ShortAnswerAcceptRegex is { Count: > 0 })
                pQ.ShortAnswerAcceptRegex.AddRange(q.ShortAnswerAcceptRegex.Where(x => !string.IsNullOrWhiteSpace(x)));
            if (q.ModelAnswers is { Count: > 0 })
                pQ.ModelAnswers.AddRange(q.ModelAnswers.Where(x => !string.IsNullOrWhiteSpace(x)));
        }

        return pQ;
    }

    private static List<FlowChartNode> BuildFlowChartNodes(IReadOnlyCollection<string>? orderCorrects)
    {
        if (orderCorrects is not { Count: > 0 }) return new List<FlowChartNode>();

        var nodes = ExamDeliveryLayout.FlowKeys(orderCorrects)
            .Select(key => new FlowChartNode
            {
                Key = key,
                Label = key.Replace("-", " ").Trim()
            })
            .ToList();

        return nodes;
    }
}
