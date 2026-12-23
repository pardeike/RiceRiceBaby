#!/usr/bin/env bash
# Runs the romance and delivery contracts, builds the project in Source/ and its BridgeTools
# companion, and writes and verifies the package. The default configuration is Release.
# With RIMWORLD_MOD_DIR set, the deploy guard also installs the mod.
# Prints "ok", or the failed step and the log path.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
cd "$root"
export PYTHONDONTWRITEBYTECODE=1
project="$(ls Source/*.csproj)"
mkdir -p .builds artifacts
log="$root/.builds/build.log"
exec 3>&1
exec >"$log" 2>&1
step="arguments"
child=""
finish() {
	local status=$?
	if ((status == 0)); then
		printf 'ok\n' >&3
	else
		printf 'Failed: %s (exit %s). Log: %s\n' "$step" "$status" "$log" >&3
		tail -25 "$log" >&3
	fi
}
cancel() {
	if [[ -n "$child" ]]; then
		kill -TERM "$child" 2>/dev/null || true
		wait "$child" 2>/dev/null || true
	fi
	exit "$1"
}
run() {
	step="$1"
	shift
	"$@" &
	child=$!
	wait "$child"
	child=""
}
trap finish EXIT
trap 'cancel 130' INT
trap 'cancel 143' TERM

args=()
configuration=(-c Release)
for arg in "$@"; do
	case "$(printf '%s' "$arg" | tr '[:upper:]' '[:lower:]')" in
		*rimworld_mod_dir*)
			printf 'Set RIMWORLD_MOD_DIR in the environment, not as an MSBuild argument.\n'
			exit 2
			;;
		-c | -c[:=]* | --configuration* | *configuration=*) configuration=() ;;
	esac
	args+=("$arg")
done
build=(dotnet build "$project" --nologo -v:q ${configuration[@]+"${configuration[@]}"} ${args[@]+"${args[@]}"})

if [[ -n "${RIMWORLD_MOD_DIR:-}" ]]; then
	run "deployment preflight" python3 scripts/rimworld_deploy_guard.py check-stopped
fi
run "romance contracts" dotnet run --project Contracts/RiceRiceBaby.Contracts.csproj -c Release
run "delivery contracts" python3 Contracts/test_delivery.py
run "build and package${RIMWORLD_MOD_DIR:+, then deploy}" "${build[@]}"
