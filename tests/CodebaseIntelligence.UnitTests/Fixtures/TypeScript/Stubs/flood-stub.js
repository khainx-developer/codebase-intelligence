const rootPath = process.argv[2];
if (!rootPath) {
  process.exit(2);
}

process.stdout.write("x".repeat(256 * 1024));