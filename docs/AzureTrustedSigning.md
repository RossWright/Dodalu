# Azure Artifact Signing (Trusted Signing)

Publisher-scoped code signing for Windows Velopack releases via Azure Artifact
Signing. Identity validation and the `public-trust` certificate profile are
already set up for Pross Co. CI signs `win-beta` / `win-stable` packs; Linux
artifacts stay unsigned (Authenticode is Windows-only).

Official overview: [Azure Artifact Signing](https://learn.microsoft.com/en-us/azure/artifact-signing/).
Velopack: [code signing](https://docs.velopack.io/packaging/code-signing) /
`--azureTrustedSignFile`.

## Why Artifact Signing

- Cloud signing (no USB token / on-prem HSM)
- Publisher identity tied to a verified organization
- Typical indie cost ballpark: **~$10/month** per publisher identity
- Velopack invokes `signtool` with the bundled Artifact Signing dlib

## Publisher-scoped (not per app)

Signing is tied to **your verified publisher identity** (Pross Co), not Dodalu.
One Basic plan + one identity validation + one Public Trust certificate profile
can sign Dodalu, other desktop apps, installers, MCP exes.

| Resource | Name in use | Notes |
|----------|-------------|-------|
| Resource group | (your RG) | Shared across products |
| Artifact Signing account | `rosswright-signing` | Logical container |
| Identity validation | Pross Co | Completed |
| Certificate profile | `public-trust` | Public Trust, Program type None |

## One-time Azure setup (done)

1. Azure subscription + Artifact Signing account + identity validation (**Succeeded**).
2. Certificate profile `public-trust` (**Active**).
3. App registration (e.g. `dodalu-signing-ci`) with **federated credential**.
4. Role **Artifact Signing Certificate Profile Signer** on the signing account →
   that app (User, group, or service principal — not Managed identity).
5. GitHub secrets on private `RossWright/Dodalu` (see below).

### Federated credential (critical)

Beta releases run on **tags** / `workflow_dispatch`, not only pushes to `main`.
The Windows pack job uses GitHub Environment **`release`**.

In Entra → App registration → Federated credentials, use:

| Field | Value |
|-------|--------|
| Scenario | GitHub Actions deploying Azure resources |
| Organization | `RossWright` |
| Organization ID | `7093920` |
| Repository | `Dodalu` |
| Repository ID | `1277351364` |
| Entity type | **Environment** |
| GitHub environment name | `release` |
| Name | e.g. `github-dodalu-release` |

A credential scoped only to branch `main` will **fail** on tag-driven beta
builds. Keep or delete the branch credential; the Environment one is required
for `release-beta.yml`.

### GitHub secrets

| Secret | Value |
|--------|--------|
| `AZURE_CLIENT_ID` | App registration application (client) ID |
| `AZURE_TENANT_ID` | Directory (tenant) ID |
| `AZURE_SUBSCRIPTION_ID` | Subscription ID |
| `AZURE_TRUSTED_SIGNING_ACCOUNT` | `rosswright-signing` |
| `AZURE_TRUSTED_SIGNING_PROFILE` | `public-trust` |
| `AZURE_TRUSTED_SIGNING_ENDPOINT` | Region URI (must match account region), e.g. `https://eus.codesigning.azure.net` |

Plus existing feed deploy: `DODALU_RELEASES_DEPLOY_KEY` or `DODALU_RELEASES_TOKEN`.

Endpoint must match the account region or signing returns 403. Common US values:

| Region | Endpoint |
|--------|----------|
| East US | `https://eus.codesigning.azure.net` |
| West US 2 | `https://wus2.codesigning.azure.net` |
| Central US | `https://cus.codesigning.azure.net` |
| South Central US | `https://scus.codesigning.azure.net` |

## CI wiring (implemented)

`.github/workflows/release-beta.yml` → `pack-windows`:

1. `environment: release` + `id-token: write`
2. `azure/login@v2` (OIDC)
3. .NET 10 (app) + .NET 8 (Velopack Artifact Signing dlib)
4. `tools/pack-velopack.ps1` writes UTF-8-no-BOM metadata from the three
   `AZURE_TRUSTED_SIGNING_*` secrets and passes `--azureTrustedSignFile`
5. Post-pack `Get-AuthenticodeSignature` on `*-Setup.exe` (must be Valid)
6. `tools/pack-msi.ps1` signs `Dodalu-*-win-x64.msi` with the same metadata + dlib

Local unsigned packs still work when those env vars are unset.

## Local smoke (optional)

On Windows, with Azure CLI logged in as a principal that can sign:

```powershell
$env:AZURE_TRUSTED_SIGNING_ENDPOINT = "https://eus.codesigning.azure.net"
$env:AZURE_TRUSTED_SIGNING_ACCOUNT = "rosswright-signing"
$env:AZURE_TRUSTED_SIGNING_PROFILE = "public-trust"
az login
./tools/pack-velopack.ps1 -Channel win-beta -Version 0.0.0-local -Configuration Release
```

Or pass an explicit metadata file:

```powershell
./tools/pack-velopack.ps1 -Channel win-beta -Version 0.0.0-local `
  -AzureTrustedSignFile path\to\metadata.json
```

Metadata shape:

```json
{
  "Endpoint": "https://eus.codesigning.azure.net",
  "CodeSigningAccountName": "rosswright-signing",
  "CertificateProfileName": "public-trust"
}
```

Verify:

```powershell
Get-AuthenticodeSignature .\artifacts\velopack\win-beta\*-Setup.exe
```

## Cut a signed beta

1. Confirm Environment federated credential exists for `release`.
2. From a clean commit on private Dodalu:

```bash
# Prefer Actions → Promote from an approved alpha tag.
git tag v2026.0.0-19
git push origin v2026.0.0-19
```

3. Watch **Release beta** → `pack-windows` (signing) + `publish-feed`.
4. Testers: `https://dodalu.com/feed/` → Windows Setup → Properties → Digital
   Signatures should show **Pross Co**.

SmartScreen may still warn until publisher reputation accumulates; signing is
still required for a serious beta.

## Checklist

- [x] Identity validation Succeeded
- [x] Certificate profile `public-trust` Active
- [x] App registration + Certificate Profile Signer role
- [x] Federated credential for Environment `release` (not only branch `main`)
- [x] GitHub secrets set
- [x] `pack-velopack.ps1` + `release-beta.yml` signing path
- [ ] First signed tag published and Setup signature verified on a clean Windows VM

## Cost / ops

- Monitor Artifact Signing usage monthly.
- Prefer OIDC (no client secret to rotate).
- Keep a break-glass owner on the Azure subscription.
- Never put signing secrets in public `Dodalu-Releases`.
