# PasswordVault – Roadmap
> Last updated: 2026-08-26

# Known Issues

- [x] Filters are reset after editing a Password.
- [ ] Need a quicker way to edit categories.

# Quick TODO

- [x] Duplicate Entry Option
- [ ] Backup completed notification
- [ ] Quick drag and drop to add document
- [ ] Add document dialog
- [ ] Setting to show / hide TOTP

# Notes 

> This is a work in progress. 
> I will add more features as I go.

---

## Milestone 1 - Import/Export
> Goal: Let users move data in and out of PasswordVault.

- [x] `ImportExportService` - CSV export (Title, Username, Password, URL, Notes, Category, Tags)
- [x] Auto-detect CSV format by headers
- [x] Security warning dialog before plain-text export

--- 
<!-- AI generated features / TODO Change later -->

## Milestone 2 - Quick Security Wins
> Goal: Low-effort features that significantly improve security posture.

- [ ] Auto lock timer - enforce the existing `AutoLockTimeMinutes` with a `DispatcherTimer`
- [x] Clipboard auto-clear - clear clipboard 30s after copying a password
- [x] Master password change in Settings 

---

## Milestone 3 - Vault Health & Awareness
> Goal: Help users understand the security state of their vault.

- [ ] Breach detection (HIBP) - check passwords via k-anonymity API, flag compromised ones
- [ ] Duplicate password detection - compare encrypted hashes, warn on reuse
- [ ] Password age warnings - flag passwords not changed in 90+ days
- [ ] Vault health report - aggregate score: weak + reused + old + breached

---

## Milestone 4 - UX Polish
> Goal: Small features that make daily use smoother.

- [ ] Trash / soft-delete recovery - UI to view & restore `IsDeleted` entries
- [ ] Sorting options - sort password list by name, date, strength, category
- [ ] Keyboard shortcuts - Ctrl+N (new), Ctrl+F (search), Ctrl+L (lock)
- [ ] Favicon fetching - show website icons next to entries
- [x] List view options - choose what each row shows (username, category, tags, website, notes, 2FA codes) and compact rows
- [ ] More list views - switch between list, grid (tiles per entry) and table (sortable columns) layouts, remembered per page
- [ ] Group by - section the list by category, favorites or first letter
- [ ] Detail pane - select an entry to see all its fields beside the list instead of opening the edit dialog

---

## Milestone 5 - Advanced Features
> Goal: Features that set PasswordVault apart.

- [x] TOTP / 2FA codes - store a Base32 secret per entry, generate live 6-digit codes (RFC 6238), one-click copy from the password list
- [ ] Card details - cardholder name, number, expiry, CVV and brand per entry, number/CVV encrypted like the password field
- [ ] Secure notes - standalone encrypted notes (not tied to a password entry)
- [ ] Custom fields - free-form key-value pairs per entry (beyond the built-in card/2FA fields)
- [ ] Biometric unlock - Windows Hello integration (stubs already exist)

---

## Backlog / Long-Term
> Features that require significant architecture or external infrastructure.

- [ ] Browser extension (auto-fill)
- [ ] Cross-device sync (cloud-based, replace LAN sync)
- [ ] Shared vaults / password sharing
- [ ] Multiple vaults (personal/work)
- [ ] Emergency access (trusted contacts)
- [ ] Dark web monitoring (paid API)
- [ ] Nested categories / folders
- [ ] Password expiry reminders / notifications

---

## Completed ✅

- [x] Master password auth (Argon2id + AES-256-GCM)
- [x] Password CRUD (title, username, password, URL, notes)
- [x] Categories with custom color + icon
- [x] Category management (add/edit/delete)
- [x] Password generator (random + memorable)
- [x] Password strength evaluator
- [x] Search & filter (text, category, tags, favorites, strength)
- [x] Dashboard with stats
- [x] Favorites system
- [x] Tags system
- [x] Dark/light/system theme
- [x] Database backup/restore
- [x] Configurable auto-backup - schedule (manual/on login/daily/weekly), custom save location, retention count
- [x] AI-assisted categorization - Ollama (local), Gemini, Groq, OpenRouter, OpenAI, Anthropic, Mistral, with one click free local setup and free tier hints
- [x] TOTP / 2FA codes per entry
- [x] Documents - standalone or attached to an entry, nested folders, favorites, trash, search, in-app preview for images/text, guarded "open externally" with an auto-shredded temp file, Save As
