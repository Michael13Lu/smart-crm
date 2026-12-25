import type { NextConfig } from "next";

const nextConfig: NextConfig = {
  // The page where access is allowed must not be shown inside another site (a hidden "Allow" click)
  async headers() {
    return [{
      source: "/connect",
      headers: [
        { key: "Content-Security-Policy", value: "frame-ancestors 'none'" },
        { key: "X-Frame-Options", value: "DENY" },
        { key: "Referrer-Policy", value: "no-referrer" },
      ],
    }];
  },
};

export default nextConfig;
