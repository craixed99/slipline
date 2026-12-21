import * as THREE from 'three';

/**
 * Outdoor reflection environment for PBR paint/glass/chrome: a gradient sky
 * dome with a bright sun, soft clouds band and a coloured ground, baked into
 * a PMREM cube once per biome (cheap at runtime).
 */
export function makeSkyEnv(renderer: THREE.WebGLRenderer, sky: string, horizon: string, ground: string, sunDir = new THREE.Vector3(0.4, 0.8, 0.3)): THREE.Texture {
  const scene = new THREE.Scene();
  const mat = new THREE.ShaderMaterial({
    side: THREE.BackSide, depthWrite: false,
    uniforms: {
      top: { value: new THREE.Color(sky) }, hor: { value: new THREE.Color(horizon) }, gnd: { value: new THREE.Color(ground) },
      sun: { value: sunDir.clone().normalize() },
    },
    vertexShader: `varying vec3 vDir; void main(){ vDir = normalize(position); gl_Position = projectionMatrix * modelViewMatrix * vec4(position,1.0); }`,
    fragmentShader: `uniform vec3 top; uniform vec3 hor; uniform vec3 gnd; uniform vec3 sun; varying vec3 vDir;
      void main(){
        float h = vDir.y;
        vec3 c = h > 0.0 ? mix(hor, top, pow(clamp(h,0.0,1.0), 0.6)) : mix(hor * 0.9, gnd, clamp(-h * 4.0, 0.0, 1.0));
        float band = smoothstep(0.02, 0.12, h) * (1.0 - smoothstep(0.12, 0.35, h));
        c += vec3(0.12) * band;
        float s = max(dot(normalize(vDir), sun), 0.0);
        c += vec3(1.0, 0.95, 0.85) * (pow(s, 600.0) * 40.0 + pow(s, 12.0) * 0.4);
        gl_FragColor = vec4(c, 1.0);
      }`,
  });
  scene.add(new THREE.Mesh(new THREE.SphereGeometry(10, 32, 16), mat));
  const pm = new THREE.PMREMGenerator(renderer);
  const rt = pm.fromScene(scene, 0.02);
  pm.dispose(); mat.dispose();
  return rt.texture;
}
