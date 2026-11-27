"""Frozen Feedback v2 routing excerpt for research handoff; not used by any service."""


def route(focus, call, *, verified=None):
    """Verified is an independently established O, S, or accepted variant, not a model score."""
    if verified not in (None, 'O', 'S', 'accepted_variant'):
        raise ValueError('Unsupported verification status')
    if focus is None:
        return {'action': 'listen_again', 'reason': 'no_word_mapping',
                'text': 'Bạn có thể nghe lại bản thu và thử đọc lại cả câu.'}
    word, phone = focus['word'], focus['phone']
    if phone not in ('T', 'D'):
        raise ValueError(f'Unsupported word-final phone: {phone}')
    if verified == 'accepted_variant':
        return {'action': 'no_alert', 'reason': 'accepted_variant',
                'text': f'«{word}» có cách đọc được chấp nhận trong ngữ cảnh này; không cần sửa.'}
    if call == 'C' and verified is None:
        return {'action': 'no_alert', 'reason': 'called_C', 'text': 'Không có gợi ý sửa ở từ này.'}
    if call == verified == 'O':
        return {'action': 'guide_O', 'reason': 'verified_omission',
                'text': f'Đọc lại cả từ «{word}» và giữ âm /{phone.lower()}/ ở cuối. '
                        'Không cần bật hơi mạnh hoặc thêm nguyên âm sau từ.'}
    if call == verified == 'S':
        return {'action': 'guide_S', 'reason': 'verified_substitution',
                'text': f'Đọc lại cả từ «{word}», chú ý đối chiếu âm /{phone.lower()}/ cuối từ với cách đọc chuẩn.'}
    # shortcut: the demo has no independent verification feed; require one before enabling specific correction.
    reason = f'unverified_{call}' if verified is None and call in ('S', 'O') else 'insufficient_evidence'
    return {'action': 'listen_again', 'reason': reason,
            'text': f'Bạn có thể nghe lại và thử đọc lại cả từ «{word}».'}
