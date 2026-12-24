from types import SimpleNamespace

import pytest

import enhancer

LINES = ["therapist: привет [PERSON_1] как дела", "client: работаю в [ORG_1]"]


def client(answer):
    def generate_content(**_):
        return SimpleNamespace(parsed=answer)

    return SimpleNamespace(models=SimpleNamespace(generate_content=generate_content))


def test_corrected_lines_are_returned():
    answer = ["therapist: Привет, [PERSON_1], как дела?", "client: Работаю в [ORG_1]."]
    assert enhancer.enhance(client(answer), LINES) == answer


@pytest.mark.parametrize(
    "answer",
    [
        None,
        LINES[:1],
        ["therapist: Привет, Анна, как дела?", LINES[1]],
        [LINES[0], "client: Работаю в [ORG_1] с [PERSON_1]"],
        [LINES[0], "therapist: Работаю в [ORG_1]"],
    ],
)
def test_changed_structure_is_rejected_without_quoting_the_dialogue(answer):
    with pytest.raises(enhancer.EnhancementError) as error:
        enhancer.enhance(client(answer), LINES)
    assert not any(word in str(error.value) for word in ("Привет", "Работаю", "Анна"))


def test_swapped_people_are_rejected():
    with pytest.raises(enhancer.EnhancementError):
        enhancer.enhance(
            client(["client: [PERSON_2] ударил [PERSON_1]"]),
            ["client: [PERSON_1] ударил [PERSON_2]"],
        )


def test_a_line_that_lost_its_negation_stays_as_it_was():
    lines = ["client: я не хочу умирать", "client: мне плохо"]
    answer = ["client: Я хочу умирать.", "client: Мне плохо."]
    assert enhancer.enhance(client(answer), lines) == [lines[0], answer[1]]


def test_a_negation_that_moved_to_another_word_is_not_taken():
    lines = [
        "client: я не хочу жить хочу умереть",
        "client: нет я не хочу жить хочу умереть",
        "client: я не хочу есть",
    ]
    answer = [
        "client: Я хочу жить, не хочу умереть.",
        "client: Нет, я не хочу умереть, хочу жить.",
        "client: Я не хочу есть.",
    ]
    assert enhancer.enhance(client(answer), lines) == [*lines[:2], answer[2]]
