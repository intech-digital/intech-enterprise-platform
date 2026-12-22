'use strict';

const { spawnSync } = require('node:child_process');
const net = require('node:net');
const path = require('node:path');
const runtime = require('./sales-demo-runtime.cjs');
const { accountHints, formatHints } = require('./demo-accounts.cjs');
const file = path.join(runtime.root, '.local/demo/manifest.json');
class DemoStartError extends Error {}

async function checkDemoPorts() {
  for (const port of runtime.demoPorts) {
    await new Promise((resolve, reject) => {
      const probe = net.createServer();
      probe.once('error', () => reject(new DemoStartError(
        `Cổng Demo ${port} chưa sẵn sàng. Nếu Demo đang chạy, dùng node tools/demo.cjs stop trước.`)));
      probe.listen({ host: '127.0.0.1', port, exclusive: true }, () => probe.close(resolve));
    });
  }
}

async function main(command) {
  switch (command) {
    case 'setup':
      await runtime.prepare(file);
      break;
    case 'start': {
      await checkDemoPorts();
      const build = spawnSync('dotnet', ['build', 'Intech.slnx', '-p:RestoreLockedMode=true', '--nologo'], {
        cwd: runtime.root, stdio: 'inherit', windowsHide: true,
      });
      if (build.status !== 0) throw new DemoStartError('Build Demo thất bại. Kiểm tra kết quả build; dịch vụ Demo chưa khởi động.');
      await runtime.serve(file);
      console.log('Chạy node tools/demo.cjs accounts để xem trường mật khẩu cần dùng.');
      break;
    }
    case 'accounts':
      console.log(formatHints(accountHints(path.dirname(file))));
      break;
    case 'stop':
      runtime.stop(file);
      break;
    default:
      console.error('Cách dùng: node tools/demo.cjs setup|start|stop|accounts');
      process.exitCode = 1;
  }
}

main(process.argv[2]).catch(error => {
  console.error(error instanceof DemoStartError || error instanceof runtime.DemoDockerError
    ? error.message
    : 'Demo command failed safely. Existing data/configuration was not reset; inspect only project-owned resources.');
  process.exitCode = 1;
});
