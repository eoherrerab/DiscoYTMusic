# Translations

One file per game language, embedded in the DLL by `build.sh`. The mod follows the game's language
(I2 Localization) and falls back to the English text in `src/Common/Text.cs` for anything missing.

Format: one `Key = text` per line (`#` starts a comment, `\n` is a line break). Keep `{0}`/`{1}` as they are;
texts carry no formatting (colors and sizes are set by the mod). Check with `python3 tools/check_translations.py`.

| File | Game language |
|---|---|
| es | Spanish |
| pt-BR | Portuguese (Brazil) |
| fr | French |
| de | German |
| it | Italian |
| pl | Polish |
| ru | Russian |
| tr | Turkish |
| ja | Japanese |
| ko | Korean |
| zh-Hans | Chinese (Simplified) |
| zh-Hant | Chinese (Traditional) |
