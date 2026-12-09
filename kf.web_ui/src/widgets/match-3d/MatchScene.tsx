import { useEffect, useRef, useState } from 'react';
import type { AttackedSquare, MatchEvent, MatchState, Position } from '@/entities/match';
import { BOARD_SIZE, matchFighters } from '@/entities/match';
import { boardToWorld, facingRotation, isBonusVisible } from './coordinates';

const THREE_MODULE = import('three');

type MatchSceneProps = {
    state: MatchState;
    events: readonly MatchEvent[];
    previousState?: MatchState;
    attackedSquares: readonly AttackedSquare[];
    reducedMotion: boolean;
    onRendererError: () => void;
    fullscreen: boolean;
    onToggleFullscreen: () => void;
};

type Highlight = { fighterId: string; until: number; kind: 'attack' | 'hit' | 'shield' | 'death' };

const COLORS = { floor: 0x243044, light: 0x35455d, dark: 0x1c2839, boundary: 0xf2b84b };

export function MatchScene({ state, events, previousState, attackedSquares, reducedMotion, onRendererError, fullscreen, onToggleFullscreen }: MatchSceneProps) {
    const containerRef = useRef<HTMLDivElement>(null);
    const canvasRef = useRef<HTMLCanvasElement>(null);
    const [failed, setFailed] = useState(false);
    const [highlight, setHighlight] = useState<Highlight | null>(null);
    const transition = useRef<{ turnNumber: number; startedAt: number; previousState?: MatchState }>({
        turnNumber: state.turnNumber,
        startedAt: 0,
        previousState,
    });
    const latest = useRef({ state, previousState, attackedSquares, reducedMotion, highlight, onRendererError });
    useEffect(() => {
        latest.current = { state, previousState, attackedSquares, reducedMotion, highlight, onRendererError };
    }, [state, previousState, attackedSquares, reducedMotion, highlight, onRendererError]);

    useEffect(() => {
        if (typeof navigator !== 'undefined' && /jsdom/i.test(navigator.userAgent)) return;
        let active = true;
        let renderer: import('three').WebGLRenderer | undefined;
        let animationFrame = 0;
        let removeResize: () => void = () => {};

        const start = async () => {
            try {
                const THREE = await THREE_MODULE;
                if (!active || !canvasRef.current) return;

                const canvas = canvasRef.current;
                const scene = new THREE.Scene();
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
                renderer.setPixelRatio(Math.min(window.devicePixelRatio || 1, 1.5));
                renderer.outputColorSpace = THREE.SRGBColorSpace;

                scene.add(new THREE.HemisphereLight(0xdce9ff, 0x182130, 2.1));
                const keyLight = new THREE.DirectionalLight(0xffe4bc, 2.8);
                keyLight.position.set(-8, 18, 12);
                scene.add(keyLight);

                const ground = new THREE.Mesh(
                    new THREE.PlaneGeometry(24, 24),
                    new THREE.MeshStandardMaterial({ color: COLORS.floor, roughness: 0.95 }),
                );
                ground.rotation.x = -Math.PI / 2;
                ground.position.y = -0.13;
                scene.add(ground);

                const tiles = new THREE.Group();
                const tileGeometry = new THREE.BoxGeometry(0.96, 0.08, 0.96);
                for (let y = 0; y < BOARD_SIZE; y++) {
                    for (let x = 0; x < BOARD_SIZE; x++) {
                        const tile = new THREE.Mesh(tileGeometry, new THREE.MeshStandardMaterial({
                            color: (x + y) % 2 === 0 ? COLORS.light : COLORS.dark,
                            roughness: 0.88,
                        }));
                        tile.position.set(x - 9.5, -0.05, y - 9.5);
                        tiles.add(tile);
                    }
                }
                scene.add(tiles);

                const boundary = new THREE.Group();
                const boundaryMaterial = new THREE.MeshStandardMaterial({ color: COLORS.boundary, emissive: 0x6e4312, roughness: 0.45 });
                const boundaryGeometry = new THREE.BoxGeometry(1, 0.18, 0.12);
                for (let index = 0; index < 4; index++) {
                    const rail = new THREE.Mesh(boundaryGeometry, boundaryMaterial);
                    boundary.add(rail);
                }
                scene.add(boundary);

                const bonusGroup = new THREE.Group();
                const bonusGeometry = new THREE.OctahedronGeometry(0.25, 0);
                const bonusMaterials = new Map<string, import('three').MeshStandardMaterial>();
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
                    accent: [0xffc7a7, 0xc0efff, 0xb8f5d2, 0xffe1a5][slot],
                }));
                const attackMaterials = new Map(knightSpecs.map(({ fighter, color }) =>
                    [fighter.id, createAttackMaterial(color)] as const));
                const fallbackAttackMaterial = createAttackMaterial(0xf04444);
                for (const spec of knightSpecs) {
                    const knight = buildKnight(THREE, spec.fighter, spec.color, spec.accent);
                    knights.set(spec.fighter.id, knight);
                    scene.add(knight);
                }

                const resize = () => {
                    if (!renderer || !canvas.parentElement) return;
                    const { width, height } = canvas.parentElement.getBoundingClientRect();
                    const safeWidth = Math.max(1, width);
                    const safeHeight = Math.max(1, height);
                    renderer.setSize(safeWidth, safeHeight, false);
                    camera.aspect = safeWidth / safeHeight;
                    camera.updateProjectionMatrix();
                };
                window.addEventListener('resize', resize);
                removeResize = () => window.removeEventListener('resize', resize);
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
                    for (const fighter of currentFighters)
                        placeKnight(knights.get(fighter.id), fighter, previousFighters.find(other => other.id === fighter.id)?.position, progress);
                    placeBoundary(boundary, currentState, transitionPrevious, progress);
                    updateBonuses(THREE, bonusGroup, bonusGeometry, bonusMaterials, currentState);
                    updateAttacks(THREE, attackGroup, attackGeometry, attackMaterials, fallbackAttackMaterial, current.attackedSquares);
                    const currentHighlight = current.highlight && current.highlight.until > now ? current.highlight : null;
                    for (const [id, knight] of knights) {
                        knight.scale.setScalar(currentHighlight?.fighterId === id && ['hit', 'attack'].includes(currentHighlight.kind) ? 1.16 : 1);
                        knight.rotation.y = facingRotation(currentFighters.find(fighter => fighter.id === id)?.direction ?? 'North');
                        knight.rotation.z = currentHighlight?.fighterId === id && currentHighlight.kind === 'death' ? Math.PI / 2 : 0;
                        setKnightMaterialColor(THREE, knight, currentHighlight?.fighterId === id && ['hit', 'shield'].includes(currentHighlight.kind));
                    }
                    renderer.render(scene, camera);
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
                    renderer?.dispose();
                    tileGeometry.dispose();
                    bonusGeometry.dispose();
                    attackGeometry.dispose();
                    attackMaterials.forEach((material) => material.dispose());
                    fallbackAttackMaterial.dispose();
                    bonusMaterials.forEach((material) => material.dispose());
                    scene.traverse((object) => {
                        if (object instanceof THREE.Mesh) {
                            object.geometry.dispose();
                            const material = object.material;
                            if (Array.isArray(material)) material.forEach((item) => item.dispose());
                            else material.dispose();
                        }
                    });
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
            'MainWeaponAttacked', 'FighterDamaged', 'AttackBlocked', 'ShieldRaised', 'GameEnded',
        ].includes(item.eventType));
        if (!event?.subjectId) return;
        const kind = event.eventType === 'FighterDamaged' ? 'hit' : event.eventType === 'AttackBlocked' || event.eventType === 'ShieldRaised'
            ? 'shield' : event.eventType === 'GameEnded' ? 'death' : 'attack';
        setHighlight({ fighterId: event.subjectId, kind, until: performance.now() + 360 });
    // The event frame is keyed by its turn number, which is unique per match stream.
    // oxlint-disable-next-line react-hooks/exhaustive-deps
    }, [eventTurn, previousState, reducedMotion]);

    return (
        <div ref={containerRef} className={`relative overflow-hidden rounded-lg border border-slate-700 bg-slate-950 ${fullscreen ? 'aspect-square h-[min(90vh,90vw)] w-[min(90vh,90vw)]' : 'aspect-square w-full'}`} data-testid="match-3d-scene">
            <canvas
                ref={canvasRef}
                aria-label={`3D battlefield, turn ${state.turnNumber}. ${matchFighters(state).map(fighter => fighter.name).join(' versus ')}.`}
                role="img"
                data-testid="match-3d-canvas"
                className="block h-full w-full touch-none cursor-grab active:cursor-grabbing"
            />
            <div className="absolute right-2 top-2 flex gap-1">
                <span className="rounded bg-slate-950/75 px-2 py-1 text-[11px] text-white">Drag to rotate · scroll to zoom</span>
                <button type="button" onClick={onToggleFullscreen} aria-label={fullscreen ? 'Exit fullscreen' : 'Enter fullscreen'} className="rounded bg-slate-950/80 px-2 py-1 text-xs font-semibold text-white hover:bg-slate-800">
                    {fullscreen ? 'Exit fullscreen' : 'Fullscreen'}
                </button>
            </div>
            {failed && <p className="absolute inset-0 grid place-items-center bg-slate-950 text-sm text-white">3D renderer unavailable. Showing the 2D battlefield.</p>}
            <span className="sr-only">{matchFighters(state).map(fighter => `${fighter.name} at ${fighter.position.x}, ${fighter.position.y}.`).join(' ')}</span>
        </div>
    );
}

function buildKnight(THREE: typeof import('three'), fighter: MatchState['fighter1'], color: number, accent: number): import('three').Group {
    const group = new THREE.Group();
    const armor = new THREE.MeshStandardMaterial({ color, roughness: 0.52, metalness: 0.18 });
    const bright = new THREE.MeshStandardMaterial({ color: accent, roughness: 0.45, metalness: 0.28 });
    const dark = new THREE.MeshStandardMaterial({ color: 0x263040, roughness: 0.7 });
    addMesh(THREE, group, new THREE.CylinderGeometry(0.25, 0.32, 0.62, 7), armor, [0, 0.46, 0]);
    addMesh(THREE, group, new THREE.SphereGeometry(0.25, 8, 6), bright, [0, 0.95, 0]);
    addMesh(THREE, group, new THREE.ConeGeometry(0.12, 0.45, 5), armor, [0, 1.29, 0]);
    addMesh(THREE, group, new THREE.BoxGeometry(0.32, 0.38, 0.12), bright, [-0.3, 0.47, 0.06]);
    buildMainWeapon(THREE, group, fighter.mainWeapon, bright, dark);
    buildOffhand(THREE, group, fighter.offhandItem, bright, dark);
    addMesh(THREE, group, new THREE.CylinderGeometry(0.25, 0.34, 0.08, 7), dark, [0, 0.08, 0]);
    return group;
}

function buildMainWeapon(THREE: typeof import('three'), group: import('three').Group, weapon: string, metal: import('three').Material, grip: import('three').Material) {
    if (weapon === 'Bow') {
        addMesh(THREE, group, new THREE.TorusGeometry(0.34, 0.045, 5, 8, Math.PI), metal, [0.38, 0.69, 0]);
        addMesh(THREE, group, new THREE.CylinderGeometry(0.012, 0.012, 0.62, 4), grip, [0.38, 0.69, 0]);
        addMesh(THREE, group, new THREE.CylinderGeometry(0.012, 0.012, 0.56, 4), metal, [0.38, 0.69, 0.08]);
        return;
    }
    addMesh(THREE, group, new THREE.BoxGeometry(0.06, 0.42, 0.08), grip, [0.36, 0.56, 0]);
    if (weapon === 'Spear') {
        // The spear is a long, unmistakable forward-pointing shaft. It sits
        // above the fighter and extends past the helmet, unlike the compact sword.
        addMesh(THREE, group, new THREE.CylinderGeometry(0.035, 0.035, 1.55, 5), grip, [0.36, 1.42, 0]);
        addMesh(THREE, group, new THREE.ConeGeometry(0.14, 0.48, 5), metal, [0.36, 2.42, 0]);
        return;
    }
    // Give the sword a broad, tapered double-edged blade, crossguard, grip,
    // and pommel. Its silhouette stays short beside the long spear shaft.
    const blade = new THREE.BufferGeometry();
    blade.setAttribute('position', new THREE.Float32BufferAttribute([
        -0.13, 0.88, -0.035,  0.13, 0.88, -0.035,  0, 1.43, -0.012,
        -0.13, 0.88,  0.035,  0, 1.43,  0.012,  0.13, 0.88,  0.035,
        -0.13, 0.88, -0.035,  0, 1.43, -0.012,  0, 1.43, 0.012,
         0.13, 0.88, -0.035,  0.13, 0.88,  0.035,  0, 1.43, 0.012,
    ], 3));
    blade.computeVertexNormals();
    const bladeMaterial = metal.clone();
    if ('side' in bladeMaterial) bladeMaterial.side = THREE.DoubleSide;
    addMesh(THREE, group, blade, bladeMaterial, [0.36, 0, 0]);
    addMesh(THREE, group, new THREE.BoxGeometry(0.07, 0.34, 0.08), grip, [0.36, 0.69, 0]);
    addMesh(THREE, group, new THREE.BoxGeometry(0.42, 0.09, 0.13), metal, [0.36, 0.88, 0]);
    addMesh(THREE, group, new THREE.SphereGeometry(0.08, 6, 5), metal, [0.36, 0.49, 0]);
}

function buildOffhand(THREE: typeof import('three'), group: import('three').Group, item: string, metal: import('three').Material, grip: import('three').Material) {
    if (item === 'Hammer') {
        addMesh(THREE, group, new THREE.CylinderGeometry(0.035, 0.035, 0.72, 5), grip, [-0.35, 0.74, 0]);
        addMesh(THREE, group, new THREE.BoxGeometry(0.38, 0.23, 0.25), metal, [-0.35, 1.2, 0]);
        return;
    }
    if (item === 'GrapplingHook') {
        addMesh(THREE, group, new THREE.CylinderGeometry(0.027, 0.027, 0.76, 5), grip, [-0.35, 0.76, 0]);
        addMesh(THREE, group, new THREE.TorusGeometry(0.15, 0.035, 5, 8, Math.PI * 1.5), metal, [-0.35, 1.22, 0]);
        addMesh(THREE, group, new THREE.ConeGeometry(0.09, 0.22, 4), metal, [-0.48, 1.34, 0]);
        return;
    }
    addMesh(THREE, group, new THREE.CylinderGeometry(0.25, 0.3, 0.12, 6), metal, [-0.34, 0.55, 0.08]);
    addMesh(THREE, group, new THREE.BoxGeometry(0.07, 0.42, 0.08), grip, [-0.34, 0.58, 0]);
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

function addMesh(
    THREE: typeof import('three'),
    group: import('three').Group,
    geometry: import('three').BufferGeometry,
    material: import('three').Material,
    position: [number, number, number],
) {
    const part = new THREE.Mesh(geometry, material);
    part.position.set(...position);
    group.add(part);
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
    const rails = group.children as import('three').Mesh[];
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
    THREE: typeof import('three'),
    group: import('three').Group,
    geometry: import('three').BufferGeometry,
    materials: Map<string, import('three').MeshStandardMaterial>,
    state: MatchState,
) {
    for (const mesh of [...group.children]) {
        group.remove(mesh);
    }
    const colors: Record<string, number> = {
        Heart: 0xf05469, Horse: 0xd8aa65, Ring: 0xf0cf54, Reverse: 0xa881f2,
        Tp: 0x55d6be, Bolt: 0xffa23f, Storm: 0x91a4c5,
    };
    for (const bonus of state.bonuses) {
        if (!isBonusVisible(bonus.isCollected, bonus.isDestroyed)) continue;
        const material = materials.get(bonus.type) ?? new THREE.MeshStandardMaterial({ color: colors[bonus.type] ?? 0xffffff, emissive: colors[bonus.type] ?? 0xffffff, emissiveIntensity: 0.16 });
        materials.set(bonus.type, material);
        const gem = new THREE.Mesh(geometry, material);
        const [x, , z] = boardToWorld(bonus.position);
        gem.position.set(x, 0.34, z);
        group.add(gem);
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
