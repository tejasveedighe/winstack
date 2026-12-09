#!/usr/bin/env bash
set -euo pipefail
cd -- "$(dirname -- "${BASH_SOURCE[0]}")"

pod=${WINSTACK_POD:-winstack}
port=${WINSTACK_PORT:-8080}
data_volume=${WINSTACK_DATA_VOLUME:-$pod-data}
logs_volume=${WINSTACK_LOGS_VOLUME:-$pod-logs}
results_volume=${WINSTACK_TEST_RESULTS_VOLUME:-$pod-test-results}
app_image=localhost/$pod-app:deploy
test_image=localhost/$pod-tests:deploy
pod_id=

report_failure() {
    local status=$?
    if (( status != 0 )); then
        printf 'Deployment failed. Test report volume: %s\n' "$results_volume" >&2
        if [[ -n $pod_id ]]; then
            podman logs "$pod-tests" >&2 || true
            podman pod rm --force "$pod_id" >/dev/null || true
        fi
    fi
}
trap report_failure EXIT

command -v curl >/dev/null
podman network create --ignore "$pod" >/dev/null
for volume in "$data_volume" "$logs_volume" "$results_volume"; do
    podman volume create --ignore "$volume" >/dev/null
done
pod_id=$(podman pod create --name "$pod" --network "$pod" --publish "$port:8080")

podman build --file Containerfile --tag "$app_image" .
podman build --file Containerfile --target test --tag "$test_image" .
podman create --pod "$pod_id" --name "$pod-tests" --init-ctr=always \
    --volume "$results_volume:/test-results" "$test_image" >/dev/null
podman create --pod "$pod_id" --name "$pod-web" \
    --volume "$data_volume:/data" --volume "$logs_volume:/logs" \
    "$app_image" >/dev/null

podman pod start "$pod_id"
curl --fail --silent --show-error --retry 10 --retry-all-errors --retry-delay 1 \
    --output /dev/null "http://127.0.0.1:$port/_framework/blazor.web.js"
printf 'Deployment successful. WinStack is listening on port %s. Test report volume: %s\n' \
    "$port" "$results_volume"
