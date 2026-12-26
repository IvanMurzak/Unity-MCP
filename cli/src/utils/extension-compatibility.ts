// Mirror of the core package's extensions.compatibility.json, checked against C#/installer mirrors.
export const UNITY_EXTENSION_COMPATIBILITY: Readonly<Record<string, Readonly<Record<string, string>>>> = {
  'com.ivanmurzak.unity.mcp.inputsystem': { 'com.unity.inputsystem': '1.19.0' },
  'com.ivanmurzak.unity.mcp.navigation': { 'com.unity.ai.navigation': '2.0.10' },
  'com.ivanmurzak.unity.mcp.probuilder': { 'com.unity.probuilder': '6.1.3' },
  'com.ivanmurzak.unity.mcp.tilemap': { 'com.unity.2d.tilemap.extras': '7.0.1' },
};

export function unityExtensionDependencies(packageId: string, unityVersion: string): Readonly<Record<string, string>> {
  const match = /^(\d+)\.(\d+)/.exec(unityVersion);
  if (!match || Number(match[1]) < 6000 || (Number(match[1]) === 6000 && Number(match[2]) < 6)) return {};
  return UNITY_EXTENSION_COMPATIBILITY[packageId] ?? {};
}

/** Whether a Unity version ("6000.3.1f1") is at least `minUnityVersion` ("6000.0"). An unknown version counts as supported. */
export function supportsUnity(unityVersion: string, minUnityVersion: string | undefined): boolean {
  const editor = /^(\d+)\.(\d+)/.exec(unityVersion);
  const minimum = /^(\d+)\.(\d+)/.exec(minUnityVersion ?? '');
  if (!editor || !minimum) return true;
  const major = Number(editor[1]) - Number(minimum[1]);
  return major > 0 || (major === 0 && Number(editor[2]) >= Number(minimum[2]));
}
