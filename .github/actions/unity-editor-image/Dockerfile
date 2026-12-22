# The layout of game-ci's unityci/editor `base` images (game-ci/docker, images/ubuntu/editor): the editor in $UNITY_PATH and
# the `unity-editor` launcher. The editor itself stays in the workspace, which every container of these workflows mounts at
# /github/workspace: packing its 8 GB into a layer takes 7 minutes.
FROM unityci/base:ubuntu-3.2.2
COPY --chmod=755 unity-editor /usr/bin/unity-editor
RUN rm -rf "$UNITY_PATH" && mkdir -p "$(dirname "$UNITY_PATH")" && ln -s /github/workspace/.unity-editor "$UNITY_PATH"
