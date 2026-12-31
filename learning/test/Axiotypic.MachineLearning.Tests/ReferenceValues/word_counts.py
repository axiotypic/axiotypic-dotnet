"""Write the words and counts of made-up documents, and held-out predictions from scikit-learn.

The rule for a word is written out again here, from Python's own Unicode data. scikit-learn makes the counts and chooses
the words of each fold. It also joins adjacent words into pairs, and weights the words by how rare they are.
"""

import json
import unicodedata
from importlib.metadata import version
from pathlib import Path

import numpy as np
from sklearn.feature_extraction.text import CountVectorizer, TfidfTransformer
from sklearn.linear_model import Ridge
from sklearn.model_selection import KFold, cross_val_predict
from sklearn.pipeline import make_pipeline
from sklearn.preprocessing import FunctionTransformer

DOCUMENTS = 60

# The weights come from the first documents. The others contain words that these do not.
WEIGHT_DOCUMENTS = 8

# The six documents that the issue for this feature solves by hand.
FRUIT = ["red apple", "green apple", "red pear", "green pear plum", "red plum", "fig apple"]
FRUIT_TARGETS = [1, 2, 3, 4, 6, 2.5]

# cspell:disable
VOCABULARY = [
    "the", "The", "THE", "cat", "Cat", "dog", "sat", "don't", "e-mail", "snake_case", "3rd", "42", "x2",
    "café", "cafe\u0301", "CAFÉ", "CAFE\u0301", "naïve", "I", "İstanbul", "I\u0307stanbul", "ISTANBUL", "ırmak",
    "ΟΔΟΣ", "οδος", "ΣΟΦΟΣ", "Straße", "STRASSE", "H\u0331", "\u1e96", "\u212bngström", "Ångström",
    "ПРИВЕТ", "привет", "Йод", "И\u0306од", "नमस्ते", "हिन्दी", "שָׁלוֹם", "مرحبا", "٣٤", "한국어",
    unicodedata.normalize("NFD", "한국어"), "東京", "a\u0323\u0301", "a\u0301\u0323", "\u0301x", "½", "x²", "Ⅳ",
    "co\u00adop", "می\u200cخواهم", "\U00010400\U00010428", "\U0001d400", "😀", "1\ufe0f\u20e3",
]
# cspell:enable
SEPARATORS = [" ", " ", " ", ", ", ". ", "\n", "/", " — ", "\u00a0", "’"]


def words(text):
    """Return each run of letters, decimal digits and the marks after them, in lower case and in normal form C."""
    runs, run = [], ""
    for character in [*text, " "]:
        category = unicodedata.category(character)
        if category[0] == "L" or category == "Nd" or (category[0] == "M" and run):
            run += character
        elif run:
            runs.append(unicodedata.normalize("NFC", unicodedata.normalize("NFC", run).lower()))
            run = ""
    return runs


def count(documents, longest, min_documents=1):
    """Return the names in the order of .NET, and the counts of each document, for runs of up to `longest` words."""
    # A tokenizer gives scikit-learn the words, and leaves it to join them with a space.
    vectorizer = CountVectorizer(
        tokenizer=words, lowercase=False, token_pattern=None, ngram_range=(1, longest), min_df=min_documents
    )
    counts = vectorizer.fit_transform(documents).tocsr()
    counts.sort_indices()

    # scikit-learn sorts by code point, and .NET by UTF-16 code. They differ only for characters above U+FFFF.
    names = vectorizer.get_feature_names_out().tolist()
    assert names == sorted(names)
    rows = [dict(sorted((names[j], int(row[0, j])) for j in row.indices)) for row in counts]
    return sorted(names, key=lambda name: name.encode("utf-16-be")), rows


def weigh(documents, training):
    """Return the weight of each word in the first `training` documents, and the weighted counts of every document."""
    vectorizer = CountVectorizer(analyzer=words)
    transformer = TfidfTransformer(sublinear_tf=True).fit(vectorizer.fit_transform(documents[:training]))
    weighted = transformer.transform(vectorizer.transform(documents)).tocsr()
    weighted.sort_indices()

    names = vectorizer.get_feature_names_out().tolist()
    weights = dict(zip(names, transformer.idf_.tolist(), strict=True))
    order = sorted(names, key=lambda name: name.encode("utf-16-be"))
    rows = [dict(sorted((names[j], float(row[0, j])) for j in row.indices)) for row in weighted]
    return {name: weights[name] for name in order}, rows


def plan(min_documents, *steps):
    # The direct solver takes dense features only.
    dense = FunctionTransformer(lambda counts: counts.toarray(), accept_sparse=True)
    counter = CountVectorizer(analyzer=words, min_df=min_documents)
    return make_pipeline(counter, *steps, dense, Ridge(1.0, solver="cholesky"))


def main():
    generator = np.random.default_rng(504)
    documents = [""]
    while len(documents) < DOCUMENTS:
        parts = generator.choice(len(VOCABULARY), generator.integers(1, 25))
        ends = generator.choice(len(SEPARATORS), len(parts))
        documents.append("".join(VOCABULARY[i] + SEPARATORS[j] for i, j in zip(parts, ends, strict=True)))
    targets = generator.normal(5, 2, DOCUMENTS).round(3).tolist()

    names, rows = count(documents, 1)
    pair_names, pair_rows = count(documents, 2, min_documents=2)
    weights, weighted_rows = weigh(documents, WEIGHT_DOCUMENTS)

    # Hold out the first and fourth documents. The other choice of words looks at the held-out documents too.
    held_out, training = [0, 3], [1, 2, 4, 5]
    texts, values = np.array(FRUIT, dtype=object), np.array(FRUIT_TARGETS)
    fruit = plan(2).fit(texts[training], values[training]).predict(texts[held_out])
    np.testing.assert_allclose(fruit, [3.375, 3.375], rtol=1e-14)
    every_count = CountVectorizer(analyzer=words, min_df=2).fit_transform(FRUIT).toarray()
    leaky = Ridge(1.0, solver="cholesky").fit(every_count[training], values[training]).predict(every_count[held_out])

    result = {
        "versions": {package: version(package) for package in ("numpy", "scikit-learn", "scipy")}
        | {"unicode": unicodedata.unidata_version},
        "documents": documents,
        "words": names,
        "counts": rows,
        "words_and_pairs": pair_names,
        "pair_counts": pair_rows,
        "targets": targets,
        "min_documents": 4,
        "folds": 5,
        "held_out": cross_val_predict(plan(4), documents, targets, cv=KFold(5)).tolist(),
        "fruit_from_all_documents": leaky.tolist(),
        "weight_documents": WEIGHT_DOCUMENTS,
        "word_weights": weights,
        "weighted_counts": weighted_rows,
        "held_out_weighted": cross_val_predict(
            plan(4, TfidfTransformer(sublinear_tf=True)), documents, targets, cv=KFold(5)
        ).tolist(),
    }
    body = ",\n".join(f"  {json.dumps(key)}: {json.dumps(value, allow_nan=False)}" for key, value in result.items())
    Path(__file__).with_suffix(".json").write_text(f"{{\n{body}\n}}\n", encoding="utf-8", newline="\n")


if __name__ == "__main__":
    main()
