import { createPublicEnvironment } from "./public-env.mjs";

export const publicEnvironment = createPublicEnvironment({
  NEXT_PUBLIC_APP_NAME: process.env.NEXT_PUBLIC_APP_NAME,
});
