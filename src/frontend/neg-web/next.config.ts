import type { NextConfig } from "next";

const apiOrigin = (process.env.NEG_API_ORIGIN ?? "https://apineg.momken.com").replace(/\/+$/, "");

const nextConfig: NextConfig = {
  poweredByHeader: false,
  async rewrites() {
    return [
      {
        source: "/api/:path*",
        destination: `${apiOrigin}/api/:path*`,
      },
    ];
  },
};

export default nextConfig;
