# 0032 · More Ollama Cloud models

Independent of the key work; the first slice (0032.1).

## Config

`AgentMapping:Profiles:ollama:Models` in both `src/UnshackledWord.Tooling.WebApi/appsettings.json` and `src/UnshackledWord.Tooling.AgentWorker/appsettings.json` (keep them identical). Config keys cannot hold `:` or `.`, so the key is a slug and `Tag` carries the real tag:

```jsonc
"Models": {
  "gemma4_31b":          { "Tag": "gemma4:31b",          "InputPricePerMillion": 0, "CachedInputPricePerMillion": 0, "OutputPricePerMillion": 0 },
  "deepseek_v4_1_flash": { "Tag": "deepseek-v4.1-flash", "InputPricePerMillion": 0, "CachedInputPricePerMillion": 0, "OutputPricePerMillion": 0 },
  "glm_5_3_flash":       { "Tag": "glm-5.3-flash",       "InputPricePerMillion": 0, "CachedInputPricePerMillion": 0, "OutputPricePerMillion": 0 },
  "kimi_k3_1_pro":       { "Tag": "kimi-k3.1-pro",       "InputPricePerMillion": 0, "CachedInputPricePerMillion": 0, "OutputPricePerMillion": 0 },
  "mistral_large_4":     { "Tag": "mistral-large-4",     "InputPricePerMillion": 0, "CachedInputPricePerMillion": 0, "OutputPricePerMillion": 0 },
  "deepseek_v4_pro":     { "Tag": "deepseek-v4-pro",     "InputPricePerMillion": 0, "CachedInputPricePerMillion": 0, "OutputPricePerMillion": 0 }
}
```

- **Tags are unverified.** The five names come from the maintainer; the exact tag (size suffix such as `:671b`, dots vs dashes) must be checked against `ollama.com/library/<model>` or, with the maintainer's key, `curl -H "Authorization: Bearer $KEY" https://ollama.com/api/tags`. Write the tag exactly as that list prints it.
- **No `:cloud` / `-cloud` suffix.** That suffix is what a local Ollama daemon uses to proxy a cloud model; the profile talks to `https://ollama.com` directly, where the tag is the bare name.
- **Price 0** = flat-rate Ollama Cloud subscription ([AgentModelSettings](../../../src/UnshackledWord.Application/Features/AgentMapping/AgentProfiles.cs): 0 = free or unknown). Caps still apply: the profile's `MaxTokensPerRun` (400,000) keeps a run bounded, which matters for the subscription's usage limits rather than money.
- Per-model caps only where a model needs them (for example `MaxVersesPerPackage` for a model that breaks the schema on long packages, roadmap 0016); none are set up front.
- `AgentProfilesTests` gets a case that every `Tag` is unique (`SameTag`) and that no tag ends in `cloud`.

## Endpoint and UI

- `AgentProfileDto.models` (see [05-api-and-ui.md](05-api-and-ui.md)) lists every model with prices and caps; the default `Model` is always in the list (validation already requires it, or add it when missing).
- The model `Select` in `AgentRunDialog` and `VocabAgentRunCard` replaces the free-text override.
- Once 0032.7 exists, "Testen" on the key page lists the account's models and flags configured tags the account does not have; that is the lasting check against tag typos.

## Account models (0032.7, maintainer decision "curated + own list")

- Profile setting `AllowAccountModels` (bool, default false; `true` for `ollama`). Priced providers stay curated-only, because an unlisted model has no price and `MaxCostPerRun` would never trigger.
- The key test (and every key save) stores the account's tags in `UserAiKeys.AccountModels` (jsonb array of tags, max 500) and `ModelsCheckedAt`. No provider call while opening a dialog.
- `AgentProfileDto` per caller: `models` (curated, unchanged) plus `accountModels` (tags of the caller's own key that are not curated; empty for operator key or when the profile does not allow it).
- Dropdown: group "Kuratiert" (default first, "Standard") then group "Aus deinem Konto" with "Preis unbekannt · Profil-Limits"; a hint "Liste vom {ModelsCheckedAt}, Testen aktualisiert".
- Account-model runs use the profile's caps and schema mode; per-model caps exist only for curated models. Promoting a good account model to curated is a config change (separate commit), not a UI action.

## Not decided here

Which model becomes the default for which mode. That is a scoring question (roadmap 0018, `AgentRunScorePanel`): run Mk 1 with each model, compare scores, then change `Model` in a separate commit.
