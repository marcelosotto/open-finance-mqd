# Servidor central falso para o cliente oficial do MQD (research R1 da spec 011).
#
# O cliente oficial só fala HTTP com o proxy (PROXY_URL) e não confere a assinatura do token. Este servidor faz
# o papel do proxy e do central: entrega um token sem assinatura, a configuração central com os schemas da régua
# embutida (um endpoints.json por API) e grava cada POST /report em /saida. Taxas de validação em 101 e vazão
# vazia: toda resposta é validada. Só serve para o teste de paridade, nunca para produção.
import base64, json, os, time, itertools
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

REGUA = json.load(open('/regua/regua.json', encoding='utf-8'))
SAIDA = '/saida'
contador = itertools.count(1)

def b64(o):
    return base64.urlsafe_b64encode(json.dumps(o).encode()).rstrip(b'=').decode()

apis = {}
for s in REGUA['schemas']:
    ep = s['endpoint']
    base = '/open-banking/%s/%s' % (s['api'], s['versaoApi'])
    assert ep.startswith(base), ep
    a = apis.setdefault((s['api'], s['versaoApi']), {'base': base, 'eps': []})
    a['eps'].append({'endpoint': ep[len(base):], 'body_schema': json.dumps(s['schema']), 'header_schema': '', 'throughput': ''})

config = {
    'Version': '1.0.0',
    'ValidationSettings': {
        'APIGroupSettings': [{'group': 'Dados', 'base_path': 'dados', 'api_list': [
            {'api': api, 'base_path': api, 'version': ver, 'endpoint_base': a['base']} for (api, ver), a in apis.items()]}],
        'TransmitterValidationRate': 101, 'ReceiverValidationRate': 101,
        'ExtremelyHighTroughputValidationRate': 101, 'HighTroughputValidationRate': 101,
        'MediumTroughputValidationRate': 101, 'LowTroughputValidationRate': 101, 'VeryLowTroughputValidationRate': 101},
    'ReportSettings': {'ReportExecutionWindow': 1, 'SendOnReportNumber': 1000000},
    'SecuritySettings': {'AttributesToMask': []},
}
arquivos = {'/settings/configurationSettings.json': config}
for (api, ver), a in apis.items():
    arquivos['/settings/dados/%s/%s/response/endpoints.json' % (api, ver)] = a['eps']

class H(BaseHTTPRequestHandler):
    def _json(self, codigo, corpo):
        dados = json.dumps(corpo).encode()
        self.send_response(codigo)
        self.send_header('Content-Type', 'application/json')
        self.send_header('Content-Length', str(len(dados)))
        self.end_headers()
        self.wfile.write(dados)

    def do_GET(self):
        if self.path in arquivos:
            self._json(200, arquivos[self.path])
        else:
            self._json(404, {'erro': self.path})

    def do_POST(self):
        corpo = self.rfile.read(int(self.headers.get('Content-Length') or 0))
        if self.path == '/token':
            jwt = '%s.%s.x' % (b64({'alg': 'none', 'typ': 'JWT'}), b64({'exp': int(time.time()) + 86400 * 30}))
            self._json(200, {'access_token': jwt, 'token_type': 'Bearer', 'expires_in': 2592000})
        elif self.path == '/report':
            with open(os.path.join(SAIDA, 'report-%03d.json' % next(contador)), 'wb') as f:
                f.write(corpo)
            self._json(200, {})
        else:
            self._json(404, {'erro': self.path})

print('central pronto com', len(apis), 'APIs', flush=True)
ThreadingHTTPServer(('0.0.0.0', 8082), H).serve_forever()
