#!/usr/bin/env bash
# 启动生产构建：读取仓库根目录 .env 中的环境变量，在 deploy/app 目录运行后端（托管前端静态资源）。
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
if [[ -f "$ROOT/.env" ]]; then
  set -a
  # shellcheck disable=SC1091
  source "$ROOT/.env"
  set +a
fi

if [[ ! -f "$ROOT/deploy/app/EnterpriseServicePlatform.dll" ]]; then
  echo "未找到 deploy/app/EnterpriseServicePlatform.dll，请先执行 scripts/build.sh" >&2
  exit 1
fi

export ASPNETCORE_ENVIRONMENT="${ASPNETCORE_ENVIRONMENT:-Production}"
export ASPNETCORE_URLS="${ASPNETCORE_URLS:-http://0.0.0.0:5000}"
cd "$ROOT/deploy/app"
exec dotnet EnterpriseServicePlatform.dll
