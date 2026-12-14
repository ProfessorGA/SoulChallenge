# Bilingual localization

V3 uses language identifiers `en` and `ml`. The participant can switch via the landing or assessment header. Only the current presented question and its public option translations are sent. The interface keeps the stable option IDs and ordering when it switches scripts. PostgreSQL keeps the language preference for recovery.

The source bank contains complete parallel text. Malayalam drafts were prepared offline with IndicTrans2 from authored English text. A reviewer can compare both languages in the question bank, revise the translation, and mark that immutable version reviewed. Published sessions retain their earlier snapshots. [IndicTrans2 model and provenance](https://huggingface.co/zaidwhys/indictrans2-en-indic-dist-200M-ct2-int8)

The web font is Noto Sans Malayalam in WOFF2. The V3 PDF embeds the static font and shapes text with HarfBuzz through SkiaSharp. The bundled font license applies to both formats. [Noto Sans Malayalam](https://github.com/google/fonts/tree/main/ofl/notosansmalayalam) · [SkiaSharp HarfBuzz](https://learn.microsoft.com/en-us/dotnet/api/skiasharp.harfbuzz.skshaper)
