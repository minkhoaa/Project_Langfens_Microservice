from app.eval.eval_whisper import edit_counts, normalize_text


def test_normalize_text_preserves_contractions_and_strips_punctuation():
    assert normalize_text("God bless them! I’ll go on, forever.") == "god bless them i'll go on forever"


def test_edit_counts_computes_sub_del_ins_accurately():
    assert edit_counts(["the", "cat", "sat"], ["the", "cat", "sat"]) == (0, 0, 0)
    assert edit_counts(["the", "cat", "sat"], ["the", "dog", "sat"]) == (1, 0, 0)
    assert edit_counts(["the", "cat", "sat"], ["the", "sat"]) == (0, 1, 0)
    assert edit_counts(["the", "cat"], ["the", "big", "cat"]) == (0, 0, 1)
    assert edit_counts(["a", "b"], []) == (0, 2, 0)
