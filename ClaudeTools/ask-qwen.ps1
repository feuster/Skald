param([Parameter(Mandatory)][string]$PromptFile, [int]$NumCtx = 32768)
# Fragt das lokale Ollama-Modell qwen3-dotnet10 (nur lesend, keine Projektaenderungen). Prompt kommt aus einer Datei.
$Model = 'qwen3-dotnet10'
$prompt = Get-Content -LiteralPath $PromptFile -Raw -Encoding UTF8
$body = @{ model = $Model; prompt = $prompt; stream = $false; options = @{ num_ctx = $NumCtx; temperature = 0.2 } } | ConvertTo-Json -Depth 5
$sw = [Diagnostics.Stopwatch]::StartNew()
$r = Invoke-RestMethod -Uri 'http://localhost:11434/api/generate' -Method Post -ContentType 'application/json; charset=utf-8' -Body ([Text.Encoding]::UTF8.GetBytes($body)) -TimeoutSec 900
$r.response
"`n[qwen: $([math]::Round($sw.Elapsed.TotalSeconds,1)) s, prompt $($r.prompt_eval_count) tok, antwort $($r.eval_count) tok]"
