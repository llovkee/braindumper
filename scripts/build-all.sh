#!/usr/bin/env bash
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "${SCRIPT_DIR}/.." && pwd)"
PWA_DIR="${REPO_ROOT}/src/client-pwa"
PWA_DIST_DIR="${PWA_DIR}/dist"
API_WWWROOT_DIR="${REPO_ROOT}/src/Braindumper.Api/wwwroot"
SOLUTION_FILE="${REPO_ROOT}/braindumper.sln"

echo "==> [1/4] Building and testing PWA (${PWA_DIR})"
pushd "${PWA_DIR}" >/dev/null
if [[ ! -d node_modules ]]; then
  npm ci
fi
npm run typecheck
npm run test
npm run build
popd >/dev/null

if [[ ! -f "${PWA_DIST_DIR}/index.html" ]]; then
  echo "ERROR: Expected built PWA entrypoint at '${PWA_DIST_DIR}/index.html'." >&2
  exit 1
fi

echo "==> [2/4] Syncing PWA dist -> ${API_WWWROOT_DIR}"
rm -rf "${API_WWWROOT_DIR}"
mkdir -p "${API_WWWROOT_DIR}"
cp -R "${PWA_DIST_DIR}/." "${API_WWWROOT_DIR}/"

echo "==> [3/4] Building .NET solution (${SOLUTION_FILE})"
dotnet build "${SOLUTION_FILE}"

echo "==> [4/4] Running .NET test suite (${SOLUTION_FILE})"
dotnet test "${SOLUTION_FILE}" --no-build --verbosity normal

echo "==> Build and verification complete."
