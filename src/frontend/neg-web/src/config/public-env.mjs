const DEFAULT_APP_NAME = "National Education Gateway";
const MAX_APP_NAME_LENGTH = 100;

/**
 * @param {Record<string, string | undefined>} env
 * @returns {{ appName: string }}
 */
export function createPublicEnvironment(env = {}) {
  const configuredName = env.NEXT_PUBLIC_APP_NAME;

  if (configuredName === undefined) {
    return { appName: DEFAULT_APP_NAME };
  }

  const appName = configuredName.trim();

  if (appName.length === 0) {
    throw new Error("NEXT_PUBLIC_APP_NAME must not be empty");
  }

  if (appName.length > MAX_APP_NAME_LENGTH) {
    throw new Error("NEXT_PUBLIC_APP_NAME must be 100 characters or fewer");
  }

  return { appName };
}
