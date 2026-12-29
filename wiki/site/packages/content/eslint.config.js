import config from "@exwiki/config/eslint";

export default [
  // Fixture scripts stand in for an external tool in a test; they are not
  // application source and are not typed against this package's tsconfig.
  { ignores: ["test/fixtures/**"] },
  ...config
];
