# The layout of game-ci's unityci/editor `base` images (game-ci/docker, images/ubuntu/editor): the editor in
# $UNITY_PATH and the `unity-editor` launcher.
FROM unityci/base:ubuntu-3.2.2
ARG version
COPY editor/ $UNITY_PATH/
COPY --chmod=755 unity-editor /usr/bin/unity-editor
RUN echo "$version" > "$UNITY_PATH/version"
