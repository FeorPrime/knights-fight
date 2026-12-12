import battlefieldUrl from './models/battlefield.glb?url';
import { useEffect, useRef, useState } from 'react';
import type { AttackedSquare, MatchEvent, MatchState, Position } from '@/entities/match';
import { BOARD_SIZE, matchFighters } from '@/entities/match';
import { boardToWorld, facingRotation, isBonusVisible } from './coordinates';
import type { MovementTrace } from '../match/movementTraces';
import { BonusEffects } from '../match/BonusEffects';
import type { BonusEffect } from '../match/getBonusEffects';

const EMPTY_BLOODSTAINS: readonly Position[] = [];
const EMPTY_TRACES: readonly MovementTrace[] = [];
const THREE_MODULE = import('three');

type MatchSceneProps = {
    state: MatchState;
    events: readonly MatchEvent[];
    bonusEffects?: readonly BonusEffect[];
    previousState?: MatchState;
    bloodstains?: readonly Position[];
    traces?: readonly MovementTrace[];
    attackedSquares: readonly AttackedSquare[];
    reducedMotion: boolean;
    onRendererError: () => void;
    fullscreen: boolean;
    onToggleFullscreen: () => void;
};

type Highlight = { fighterId: string; until: number; kind: 'attack' | 'hit' | 'shield' };

const RESOLUTIONS = ['50%', '75%', '100%', '150%'] as const;
type Resolution = typeof RESOLUTIONS[number];
const RESOLUTION_KEY = 'knightfight:3d-resolution';

function savedResolution(): Resolution {
    try {
        return RESOLUTIONS.find(value => value === localStorage.getItem(RESOLUTION_KEY)) ?? '100%';
    } catch {
        return '100%';
    }
}

export function MatchScene({ state, events, bonusEffects = [], previousState, attackedSquares, traces = EMPTY_TRACES, bloodstains = EMPTY_BLOODSTAINS, reducedMotion, onRendererError, fullscreen, onToggleFullscreen }: MatchSceneProps) {
    const canvasRef = useRef<HTMLCanvasElement>(null);
    const effectsRef = useRef<HTMLDivElement>(null);
    const [resolution, setResolution] = useState(savedResolution);
    const resolutionScale = useRef(parseInt(resolution, 10) / 100);
    useEffect(() => {
        resolutionScale.current = parseInt(resolution, 10) / 100;
        try {
            localStorage.setItem(RESOLUTION_KEY, resolution);
        } catch {
            // The setting still applies for the current view.
        }
    }, [resolution]);
    const [failed, setFailed] = useState(false);
    const [highlight, setHighlight] = useState<Highlight | null>(null);
    const transition = useRef<{ turnNumber: number; startedAt: number; previousState?: MatchState }>({
        turnNumber: state.turnNumber,
        startedAt: 0,
        previousState,
    });
    const latest = useRef({ state, previousState, attackedSquares, traces, bloodstains, reducedMotion, highlight, onRendererError });
    useEffect(() => {
        latest.current = { state, previousState, attackedSquares, traces, bloodstains, reducedMotion, highlight, onRendererError };
    }, [state, previousState, attackedSquares, traces, bloodstains, reducedMotion, highlight, onRendererError]);

    useEffect(() => {
        if (typeof navigator !== 'undefined' && /jsdom/i.test(navigator.userAgent)) return;
        let active = true;
        let renderer: import('three').WebGLRenderer | undefined;
        let animationFrame = 0;
        let removeResize: () => void = () => {};

        const start = async () => {
            try {
                const [THREE, { GLTFLoader }] = await Promise.all([
                    THREE_MODULE,
                    import('three/addons/loaders/GLTFLoader.js'),
                ]);
                if (!active || !canvasRef.current) return;

                const canvas = canvasRef.current;
                const { scene: models } = await new GLTFLoader().loadAsync(battlefieldUrl);
                if (!active) {
                    disposeMeshes(THREE, models);
                    return;
                }
                const scene = new THREE.Scene();
                cleanupRef.current = () => disposeMeshes(THREE, models, scene);
                const model = (name: string) => {
                    const source = models.children.find(child => child.name === name);
                    if (!source) throw new Error(`Missing battlefield model: ${name}`);
                    return source.clone(true);
                };
                scene.background = new THREE.Color(0x101827);
                const camera = new THREE.PerspectiveCamera(37, 1, 0.1, 100);
                const cameraState = { azimuth: Math.PI / 4, elevation: 0.68, distance: 34 };
                const updateCamera = () => {
                    camera.position.set(
                        Math.sin(cameraState.azimuth) * cameraState.distance,
                        Math.sin(cameraState.elevation) * cameraState.distance,
                        Math.cos(cameraState.azimuth) * cameraState.distance,
                    );
                    camera.lookAt(0, 0, 0);
                };
                updateCamera();

                renderer = new THREE.WebGLRenderer({ canvas, antialias: true, alpha: false });
                const pixelRatio = () => Math.min(window.devicePixelRatio || 1, 1.5) * resolutionScale.current;
                renderer.setPixelRatio(pixelRatio());
                renderer.outputColorSpace = THREE.SRGBColorSpace;

                scene.add(new THREE.HemisphereLight(0xdce9ff, 0x182130, 2.1));
                const keyLight = new THREE.DirectionalLight(0xffe4bc, 2.8);
                keyLight.position.set(-8, 18, 12);
                scene.add(keyLight);

                const ground = new THREE.Mesh(
                    new THREE.PlaneGeometry(24, 24),
                    new THREE.MeshStandardMaterial({ color: 0x243044, roughness: 0.95 }),
                );
                ground.rotation.x = -Math.PI / 2;
                ground.position.y = -0.13;
                scene.add(ground);

                const tileModel = model('Tile');
                tileModel.updateMatrixWorld(true);
                const tileTransform = new THREE.Matrix4();
                tileModel.traverse(object => {
                    if (!(object instanceof THREE.Mesh)) return;
                    const tiles = new THREE.InstancedMesh(object.geometry, object.material, BOARD_SIZE * BOARD_SIZE);
                    for (let y = 0; y < BOARD_SIZE; y++) {
                        for (let x = 0; x < BOARD_SIZE; x++) {
                            const index = y * BOARD_SIZE + x;
                            tileTransform.makeTranslation(...boardToWorld({ x, y })).multiply(object.matrixWorld);
                            tiles.setMatrixAt(index, tileTransform);
                            tiles.setColorAt(index, new THREE.Color((x + y) % 2 === 0 ? 0xffffff : 0x718397));
                        }
                    }
                    scene.add(tiles);
                });

                const boundary = new THREE.Group();
                for (let index = 0; index < 4; index++) boundary.add(model('Boundary'));
                scene.add(boundary);

                const bonusGroup = new THREE.Group();
                const bonusModels = new Map(['Heart', 'Horse', 'Ring', 'Reverse', 'Tp', 'Bolt', 'Storm']
                    .map(name => [name, model(name)]));
                let displayedBonuses: MatchState['bonuses'] | undefined;
                scene.add(bonusGroup);

                const attackGroup = new THREE.Group();
                const attackGeometry = new THREE.PlaneGeometry(0.82, 0.82);
                const createAttackMaterial = (color: number) => new THREE.MeshBasicMaterial({
                    color,
                    transparent: true,
                    opacity: 0.48,
                    side: THREE.DoubleSide,
                    depthWrite: false,
                });
                scene.add(attackGroup);

                const knights = new Map<string, import('three').Group>();
                const current = latest.current;
                const knightSpecs = matchFighters(current.state).map((fighter, slot) => ({ fighter,
                    color: [0xe45161, 0x4a9fe3, 0x31a86f, 0xd9953e][slot],
                }));
                const attackMaterials = new Map(knightSpecs.map(({ fighter, color }) =>
                    [fighter.id, createAttackMaterial(color)] as const));
                const fallbackAttackMaterial = createAttackMaterial(0xf04444);
                const mainWeapons = new Set(['Sword', 'Spear', 'Bow']);
                const offhandItems = new Set(['Shield', 'Hammer', 'GrapplingHook']);
                const fighterColors = new Map(knightSpecs.map(({ fighter, color }) => [fighter.id, color]));
                const traceGroup = new THREE.Group();
                const traceGeometry = new THREE.CircleGeometry(0.17, 12);
                traceGeometry.rotateX(-Math.PI / 2);
                const traceMaterials = new Map(knightSpecs.map(({ fighter, color }) =>
                    [fighter.id, new THREE.MeshBasicMaterial({ color })] as const));
                let displayedTraces: readonly MovementTrace[] | undefined;
                scene.add(traceGroup);

                const bloodGroup = new THREE.Group();
                const bloodGeometry = new THREE.CircleGeometry(0.32, 11);
                bloodGeometry.rotateX(-Math.PI / 2);
                const bloodMaterial = new THREE.MeshBasicMaterial({ color: 0x660f17, transparent: true, opacity: 0.82, depthWrite: false });
                let displayedBloodstains: readonly Position[] | undefined;
                scene.add(bloodGroup);
                const equipment = new Map<string, string>();
                const syncKnight = (fighter: MatchState['fighter1']) => {
                    const key = JSON.stringify([fighter.mainWeapon, fighter.offhandItem]);
                    if (equipment.get(fighter.id) === key) return;
                    const knight = new THREE.Group();
                    knight.add(
                        model('Knight'),
                        model(mainWeapons.has(fighter.mainWeapon) ? fighter.mainWeapon : 'Sword'),
                        model(offhandItems.has(fighter.offhandItem) ? fighter.offhandItem : 'Shield'),
                    );
                    knight.traverse(object => {
                        if (!(object instanceof THREE.Mesh)) return;
                        const tint = (material: import('three').MeshStandardMaterial) => {
                            const clone = material.clone();
                            if (clone.name === 'Team') clone.color.setHex(fighterColors.get(fighter.id) ?? 0xe45161);
                            return clone;
                        };
                        object.material = Array.isArray(object.material) ? object.material.map(tint) : tint(object.material);
                    });
                    const old = knights.get(fighter.id);
                    if (old) {
                        old.removeFromParent();
                        old.traverse(object => {
                            if (!(object instanceof THREE.Mesh)) return;
                            const materials = Array.isArray(object.material) ? object.material : [object.material];
                            materials.forEach(material => material.dispose());
                        });
                    }
                    knights.set(fighter.id, knight);
                    equipment.set(fighter.id, key);
                    scene.add(knight);
                };
                matchFighters(current.state).forEach(syncKnight);

                const resize = () => {
                    if (!renderer || !canvas.parentElement) return;
                    const { width, height } = canvas.parentElement.getBoundingClientRect();
                    const safeWidth = Math.max(1, width);
                    const safeHeight = Math.max(1, height);
                    renderer.setSize(safeWidth, safeHeight, false);
                    camera.aspect = safeWidth / safeHeight;
                    camera.updateProjectionMatrix();
                };
                const observer = new ResizeObserver(resize);
                observer.observe(canvas.parentElement!);
                removeResize = () => observer.disconnect();
                resize();

                let dragging = false;
                let previousPointerX = 0;
                let previousPointerY = 0;
                const pointerDown = (event: PointerEvent) => {
                    dragging = true;
                    previousPointerX = event.clientX;
                    previousPointerY = event.clientY;
                    canvas.setPointerCapture(event.pointerId);
                };
                const pointerMove = (event: PointerEvent) => {
                    if (!dragging) return;
                    cameraState.azimuth -= (event.clientX - previousPointerX) * 0.008;
                    cameraState.elevation = Math.max(0.22, Math.min(1.28, cameraState.elevation + (event.clientY - previousPointerY) * 0.006));
                    previousPointerX = event.clientX;
                    previousPointerY = event.clientY;
                    updateCamera();
                };
                const pointerUp = () => { dragging = false; };
                const wheel = (event: WheelEvent) => {
                    event.preventDefault();
                    cameraState.distance = Math.max(20, Math.min(48, cameraState.distance + event.deltaY * 0.025));
                    updateCamera();
                };
                canvas.addEventListener('pointerdown', pointerDown);
                canvas.addEventListener('pointermove', pointerMove);
                canvas.addEventListener('pointerup', pointerUp);
                canvas.addEventListener('pointercancel', pointerUp);
                canvas.addEventListener('wheel', wheel, { passive: false });

                const startedAt = performance.now();
                const effectPoint = new THREE.Vector3();
                transition.current = { turnNumber: latest.current.state.turnNumber, startedAt };
                const animate = (now: number) => {
                    if (!active || !renderer) return;
                    const current = latest.current;
                    const currentState = current.state;
                    if (transition.current.turnNumber !== currentState.turnNumber) {
                        transition.current = {
                            turnNumber: currentState.turnNumber,
                            startedAt: now,
                            previousState: current.previousState,
                        };
                    }
                    const progress = current.reducedMotion ? 1 : Math.min((now - transition.current.startedAt) / 420, 1);
                    const transitionPrevious = transition.current.previousState;
                    const currentFighters = matchFighters(currentState);
                    const previousFighters = transitionPrevious ? matchFighters(transitionPrevious) : [];
                    for (const knight of knights.values()) knight.visible = false;
                    for (const fighter of currentFighters) {
                        if (!fighter.isAlive) continue;
                        syncKnight(fighter);
                        const knight = knights.get(fighter.id);
                        if (knight) knight.visible = true;
                        placeKnight(knight, fighter, previousFighters.find(other => other.id === fighter.id)?.position, progress);
                    }
                    const ratio = pixelRatio();
                    if (renderer.getPixelRatio() !== ratio) renderer.setPixelRatio(ratio);
                    placeBoundary(boundary, currentState, transitionPrevious, progress);
                    if (displayedBonuses !== currentState.bonuses) {
                        updateBonuses(bonusGroup, bonusModels, currentState);
                        displayedBonuses = currentState.bonuses;
                    }
                    updateAttacks(THREE, attackGroup, attackGeometry, attackMaterials, fallbackAttackMaterial, current.attackedSquares);
                    if (displayedTraces !== current.traces) {
                        traceGroup.clear();
                        for (const trace of current.traces) {
                            const material = traceMaterials.get(trace.fighterId);
                            if (!material) continue;
                            const marker = new THREE.Mesh(traceGeometry, material);
                            const [x, , z] = boardToWorld(trace);
                            marker.position.set(x - 0.23, 0.03, z + 0.23);
                            traceGroup.add(marker);
                        }
                        displayedTraces = current.traces;
                    }
                    if (displayedBloodstains !== current.bloodstains) {
                        bloodGroup.clear();
                        for (const position of current.bloodstains) {
                            const [x, , z] = boardToWorld(position);
                            const stain = new THREE.Mesh(bloodGeometry, bloodMaterial);
                            stain.position.set(x, 0.025, z);
                            stain.scale.z = 0.68;
                            stain.rotation.y = (position.x * 3 + position.y) % Math.PI;
                            bloodGroup.add(stain);
                        }
                        displayedBloodstains = current.bloodstains;
                    }
                    const currentHighlight = current.highlight && current.highlight.until > now ? current.highlight : null;
                    for (const [id, knight] of knights) {
                        knight.scale.setScalar(currentHighlight?.fighterId === id && ['hit', 'attack'].includes(currentHighlight.kind) ? 1.16 : 1);
                        knight.rotation.y = facingRotation(currentFighters.find(fighter => fighter.id === id)?.direction ?? 'North');
                        setKnightMaterialColor(THREE, knight, currentHighlight?.fighterId === id && ['hit', 'shield'].includes(currentHighlight.kind));
                    }
                    renderer.render(scene, camera);
                    effectsRef.current?.querySelectorAll<HTMLElement>('[data-bonus-effect]').forEach(marker => {
                        const [x, , z] = boardToWorld({ x: Number(marker.dataset.x), y: Number(marker.dataset.y) });
                        effectPoint.set(x, 0.65, z).project(camera);
                        marker.style.left = `${(effectPoint.x + 1) * 50}%`;
                        marker.style.top = `${(1 - effectPoint.y) * 50}%`;
                    });
                    animationFrame = window.requestAnimationFrame(animate);
                };
                animationFrame = window.requestAnimationFrame(animate);
                canvas.addEventListener('webglcontextlost', handleContextLost);

                function handleContextLost(event: Event) {
                    event.preventDefault();
                    if (!active) return;
                    setFailed(true);
                    latest.current.onRendererError();
                    cancelAnimationFrame(animationFrame);
                }

                const cleanupContext = () => {
                    canvas.removeEventListener('webglcontextlost', handleContextLost);
                    canvas.removeEventListener('pointerdown', pointerDown);
                    canvas.removeEventListener('pointermove', pointerMove);
                    canvas.removeEventListener('pointerup', pointerUp);
                    canvas.removeEventListener('pointercancel', pointerUp);
                    canvas.removeEventListener('wheel', wheel);
                };
                const cleanupOnUnmount = () => {
                    cancelAnimationFrame(animationFrame);
                    cleanupContext();
                    removeResize();
                    bloodGeometry.dispose();
                    bloodMaterial.dispose();
                    traceGeometry.dispose();
                    traceMaterials.forEach(material => material.dispose());
                    attackGeometry.dispose();
                    attackMaterials.forEach(material => material.dispose());
                    fallbackAttackMaterial.dispose();
                    disposeMeshes(THREE, models, scene);
                };
                cleanupRef.current = cleanupOnUnmount;
            } catch {
                if (!active) return;
                setFailed(true);
                latest.current.onRendererError();
            }
        };

        const cleanupRef: { current: () => void } = { current: () => {} };
        void start();
        return () => {
            active = false;
            cancelAnimationFrame(animationFrame);
            removeResize();
            cleanupRef.current();
            renderer?.dispose();
        };
    // The renderer setup is stable for the canvas lifetime. Live data enters through the latest ref.
    // oxlint-disable-next-line react-hooks/exhaustive-deps
    }, []);

    const eventTurn = events.length > 0 ? state.turnNumber : -1;
    useEffect(() => {
        if (eventTurn < 0 || !previousState || reducedMotion) return;
        const event = [...events].reverse().find((item) => [
            'MainWeaponAttacked', 'FighterDamaged', 'AttackBlocked', 'ShieldRaised',
        ].includes(item.eventType));
        if (!event?.subjectId) return;
        const kind = event.eventType === 'FighterDamaged' ? 'hit' : event.eventType === 'AttackBlocked' || event.eventType === 'ShieldRaised'
            ? 'shield' : 'attack';
        setHighlight({ fighterId: event.subjectId, kind, until: performance.now() + 360 });
    // The event frame is keyed by its turn number, which is unique per match stream.
    // oxlint-disable-next-line react-hooks/exhaustive-deps
    }, [eventTurn, previousState, reducedMotion]);

    return (
        <div className={`relative overflow-hidden rounded-lg border border-slate-700 bg-slate-950 ${fullscreen ? 'aspect-square h-[min(90vh,90vw)] w-[min(90vh,90vw)]' : 'aspect-square w-full'}`} data-testid="match-3d-scene">
            <canvas
                ref={canvasRef}
                aria-label={`3D battlefield, turn ${state.turnNumber}. ${matchFighters(state).map(fighter => fighter.name).join(' versus ')}.`}
                role="img"
                data-testid="match-3d-canvas"
                className="block h-full w-full touch-none cursor-grab active:cursor-grabbing"
            />
            <div ref={effectsRef} className="pointer-events-none absolute inset-0">
                <BonusEffects key={state.turnNumber} effects={bonusEffects} />
            </div>
            <div className="absolute right-2 top-2 flex gap-1">
                <span className="rounded bg-slate-950/75 px-2 py-1 text-[11px] text-white">Drag to rotate · scroll to zoom</span>
                <select aria-label="3D render resolution" value={resolution}
                    onChange={event => setResolution(RESOLUTIONS.find(value => value === event.target.value) ?? '100%')}
                    className="rounded bg-slate-950/80 px-2 py-1 text-xs text-white">
                    {RESOLUTIONS.map(value => <option key={value} value={value}>{value}</option>)}
                </select>
                <button type="button" onClick={onToggleFullscreen} aria-label={fullscreen ? 'Exit fullscreen' : 'Enter fullscreen'} className="rounded bg-slate-950/80 px-2 py-1 text-xs font-semibold text-white hover:bg-slate-800">
                    {fullscreen ? 'Exit fullscreen' : 'Fullscreen'}
                </button>
            </div>
            {failed && <p className="absolute inset-0 grid place-items-center bg-slate-950 text-sm text-white">3D renderer unavailable. Showing the 2D battlefield.</p>}
            <span className="sr-only">{matchFighters(state).filter(fighter => fighter.isAlive).map(fighter => `${fighter.name} at ${fighter.position.x}, ${fighter.position.y}.`).join(' ')}</span>
        </div>
    );
}

function disposeMeshes(THREE: typeof import('three'), ...roots: import('three').Object3D[]) {
    const geometries = new Set<import('three').BufferGeometry>();
    const materials = new Set<import('three').Material>();
    for (const root of roots) {
        root.traverse(object => {
            if (!(object instanceof THREE.Mesh)) return;
            if (object instanceof THREE.InstancedMesh) object.dispose();
            geometries.add(object.geometry);
            for (const material of Array.isArray(object.material) ? object.material : [object.material]) {
                materials.add(material);
            }
        });
    }
    geometries.forEach(geometry => geometry.dispose());
    materials.forEach(material => material.dispose());
}

function setKnightMaterialColor(THREE: typeof import('three'), knight: import('three').Group, active: boolean) {
    knight.traverse((object) => {
        if (!(object instanceof THREE.Mesh)) return;
        const materials = Array.isArray(object.material) ? object.material : [object.material];
        for (const material of materials) {
            const standard = material as import('three').MeshStandardMaterial;
            standard.emissive.setHex(active ? 0xffdc75 : 0x000000);
            standard.emissiveIntensity = active ? 0.48 : 0;
        }
    });
}

function placeKnight(
    knight: import('three').Group | undefined,
    fighter: MatchState['fighter1'],
    previous: Position | undefined,
    progress: number,
) {
    if (!knight) return;
    const from = previous ? boardToWorld(previous) : boardToWorld(fighter.position);
    const to = boardToWorld(fighter.position);
    knight.position.set(from[0] + (to[0] - from[0]) * progress, 0, from[2] + (to[2] - from[2]) * progress);
}

function placeBoundary(
    group: import('three').Group,
    state: MatchState,
    previous: MatchState | undefined,
    progress: number,
) {
    const startMinX = previous?.boundsMin.x ?? state.boundsMin.x;
    const startMinY = previous?.boundsMin.y ?? state.boundsMin.y;
    const startMaxX = previous?.boundsMax.x ?? state.boundsMax.x;
    const startMaxY = previous?.boundsMax.y ?? state.boundsMax.y;
    const minX = (startMinX + (state.boundsMin.x - startMinX) * progress) - 9.5;
    const minZ = (startMinY + (state.boundsMin.y - startMinY) * progress) - 9.5;
    const maxX = (startMaxX + (state.boundsMax.x - startMaxX) * progress) - 9.5;
    const maxZ = (startMaxY + (state.boundsMax.y - startMaxY) * progress) - 9.5;
    const rails = group.children;
    rails[0].position.set((minX + maxX) / 2, 0.11, minZ - 0.48);
    rails[0].scale.set(maxX - minX + 1.08, 1, 1);
    rails[1].position.set((minX + maxX) / 2, 0.11, maxZ + 0.48);
    rails[1].scale.set(maxX - minX + 1.08, 1, 1);
    rails[2].position.set(minX - 0.48, 0.11, (minZ + maxZ) / 2);
    rails[2].rotation.y = Math.PI / 2;
    rails[2].scale.set(maxZ - minZ + 1.08, 1, 1);
    rails[3].position.set(maxX + 0.48, 0.11, (minZ + maxZ) / 2);
    rails[3].rotation.y = Math.PI / 2;
    rails[3].scale.set(maxZ - minZ + 1.08, 1, 1);
}

function updateBonuses(
    group: import('three').Group,
    models: ReadonlyMap<string, import('three').Object3D>,
    state: MatchState,
) {
    group.clear();
    for (const bonus of state.bonuses) {
        if (!isBonusVisible(bonus.isCollected, bonus.isDestroyed)) continue;
        const token = (models.get(bonus.type) ?? models.get('Tp'))?.clone(true);
        if (!token) continue;
        const [x, , z] = boardToWorld(bonus.position);
        token.position.set(x, 0.28, z);
        group.add(token);
    }
}

function updateAttacks(
    THREE: typeof import('three'),
    group: import('three').Group,
    geometry: import('three').BufferGeometry,
    materials: ReadonlyMap<string, import('three').Material>,
    fallbackMaterial: import('three').Material,
    positions: readonly AttackedSquare[],
) {
    for (const marker of [...group.children]) group.remove(marker);
    for (const position of positions) {
        const material = materials.get(position.attackerId ?? '');
        const marker = new THREE.Mesh(geometry, material ?? fallbackMaterial);
        const [x, , z] = boardToWorld(position);
        const other = positions.find((attack) => attack.x === position.x && attack.y === position.y
            && attack.attackerId !== position.attackerId && materials.has(attack.attackerId ?? ''));
        const split = material && other?.attackerId != null;
        const offset = split ? (position.attackerId! < other.attackerId! ? -0.205 : 0.205) : 0;
        marker.position.set(x + offset, 0.02, z);
        marker.scale.x = split ? 0.5 : 1;
        marker.rotation.x = -Math.PI / 2;
        group.add(marker);
    }
}
