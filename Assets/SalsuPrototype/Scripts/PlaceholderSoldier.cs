using UnityEngine;

namespace SalsuPrototype
{
    // 기본 도형 병사 조립. 머리가 큰 블록형 병사에 나라별 투구·갑옷·무기를 얹는다 (모양 데이터는 ArmyLook, UnitLook).
    // 실제 에셋이 생기면 ArmyLook.prefabs가 이 도형을 대신한다.
    // 로컬 +z가 앞, +x가 오른손. 부대 간격(가로 0.3m, 세로 0.36m)에 맞춰 옆·앞 병사와 크게 겹치지 않는 크기로 만든다.
    public static class PlaceholderSoldier
    {
        const string BowName = "Bow";
        const float SaddleHeight = 0.24f;   // 말에 탄 병사를 올리는 높이
        const uint Wood = 0x6B4A2A, Blade = 0xD8D8D8, Skin = 0xF5C9A8, Leather = 0x4A3A2A, HorseCoat = 0x5B3A24;

        public static GameObject Build(ArmyLook look, UnitClass unitClass)
        {
            var unit = look.FindUnit(unitClass);
            uint cloth = ArmyLook.Hex(look.bodyColor), metal = ArmyLook.Hex(look.helmetColor);
            bool mounted = unitClass == UnitClass.Cavalry;

            var root = new GameObject($"Soldier_{unitClass}");
            var body = root.transform;
            if (mounted)
            {
                Horse(root.transform, cloth);
                body = new GameObject("Rider").transform;
                body.SetParent(root.transform, false);
                body.localPosition = Vector3.up * SaddleHeight;
            }

            Torso(body, look, cloth, metal, unit.plate, mounted);
            Part(body, PrimitiveType.Sphere, new Vector3(0, 0.60f, 0), Vector3.one * 0.30f, Skin);
            Head(body, unit.headgear, metal);
            Weapon(body, unit.weapon == HandWeapon.ByClass ? DefaultWeapon(unitClass) : unit.weapon, cloth);
            return root;
        }

        // 활을 놓고 손무기(나무 망치)를 든다 (궁병 돌격). 활을 든 기본 도형 병사가 아니면 그대로 둔다.
        public static void DropBow(GameObject soldier)
        {
            var bow = soldier.transform.Find(BowName);
            if (bow == null) return;
            Object.Destroy(bow.gameObject);
            Part(soldier.transform, PrimitiveType.Cube, new Vector3(0.19f, 0.46f, 0.1f), new Vector3(0.03f, 0.03f, 0.3f), Wood);
            Part(soldier.transform, PrimitiveType.Cube, new Vector3(0.19f, 0.46f, 0.26f), new Vector3(0.07f, 0.14f, 0.08f), 0x8A8F94);
        }

        static HandWeapon DefaultWeapon(UnitClass unitClass)
        {
            switch (unitClass)
            {
                case UnitClass.Archer: return HandWeapon.Bow;
                case UnitClass.Swordsman: return HandWeapon.SwordAndShield;
                default: return HandWeapon.Spear;
            }
        }

        static void Torso(Transform body, ArmyLook look, uint cloth, uint metal, bool plate, bool mounted)
        {
            uint legs = plate ? metal : Leather;
            if (mounted)
            {
                // 말 양옆으로 내린 다리
                Part(body, PrimitiveType.Cube, new Vector3(-0.13f, 0.12f, 0.02f), new Vector3(0.05f, 0.2f, 0.1f), legs);
                Part(body, PrimitiveType.Cube, new Vector3(0.13f, 0.12f, 0.02f), new Vector3(0.05f, 0.2f, 0.1f), legs);
            }
            else Part(body, PrimitiveType.Cube, new Vector3(0, 0.07f, 0), new Vector3(0.26f, 0.14f, 0.16f), legs);

            // 판금 갑옷: 겉옷은 몸통에만 입고 팔은 쇠로 보인다.
            Part(body, PrimitiveType.Cube, new Vector3(0, 0.30f, 0), new Vector3(plate ? 0.23f : 0.30f, 0.32f, 0.20f), cloth);
            if (plate)
            {
                Part(body, PrimitiveType.Cube, new Vector3(-0.14f, 0.33f, 0.01f), new Vector3(0.06f, 0.24f, 0.14f), metal);
                Part(body, PrimitiveType.Cube, new Vector3(0.14f, 0.33f, 0.01f), new Vector3(0.06f, 0.24f, 0.14f), metal);
            }
            if (look.cross)
            {
                // 앞뒤로 조금 튀어나오게 해서 가슴과 등에 모두 보인다.
                uint mark = ArmyLook.Hex(look.crossColor);
                Part(body, PrimitiveType.Cube, new Vector3(0, 0.31f, 0), new Vector3(0.055f, 0.28f, 0.212f), mark);
                Part(body, PrimitiveType.Cube, new Vector3(0, 0.34f, 0), new Vector3(0.2f, 0.055f, 0.212f), mark);
            }
        }

        static void Head(Transform body, Headgear headgear, uint metal)
        {
            switch (headgear)
            {
                case Headgear.KettleHat:
                    // 챙이 넓은 철모
                    Part(body, PrimitiveType.Sphere, new Vector3(0, 0.70f, 0), new Vector3(0.29f, 0.24f, 0.29f), metal);
                    Part(body, PrimitiveType.Cylinder, new Vector3(0, 0.69f, 0), new Vector3(0.40f, 0.012f, 0.40f), metal);
                    break;
                case Headgear.Bascinet:
                case Headgear.VisoredBascinet:
                    // 머리를 감싸고 꼭대기가 뾰족한 투구. 조금 뒤로 물려서 얼굴이 보인다
                    Part(body, PrimitiveType.Sphere, new Vector3(0, 0.625f, -0.03f), new Vector3(0.34f, 0.34f, 0.32f), metal);
                    Cone(body, new Vector3(0, 0.74f, -0.05f), Quaternion.identity, 0.22f, 0.16f, metal);
                    // 앞으로 튀어나온 얼굴 가리개
                    if (headgear == Headgear.VisoredBascinet)
                        Cone(body, new Vector3(0, 0.60f, 0.06f), Quaternion.Euler(90f, 0f, 0f), 0.27f, 0.2f, metal);
                    break;
                default:
                    Part(body, PrimitiveType.Cylinder, new Vector3(0, 0.75f, 0), new Vector3(0.36f, 0.04f, 0.36f), metal);
                    Part(body, PrimitiveType.Cube, new Vector3(0, 0.80f, 0), new Vector3(0.14f, 0.08f, 0.14f), metal);
                    break;
            }
        }

        static void Weapon(Transform body, HandWeapon weapon, uint cloth)
        {
            switch (weapon)
            {
                case HandWeapon.Bow:
                {
                    var bow = Part(body, PrimitiveType.Cube, new Vector3(0.2f, 0.42f, 0), new Vector3(0.03f, 0.42f, 0.04f), Wood);
                    bow.name = BowName;
                    bow.transform.localRotation = Quaternion.Euler(0, 0, 8f);
                    break;
                }
                case HandWeapon.Longbow:
                {
                    // 키만 한 활: 가운데는 곧고 양끝이 뒤로 휜다
                    var bow = new GameObject(BowName).transform;
                    bow.SetParent(body, false);
                    bow.localPosition = new Vector3(0.19f, 0.50f, 0.06f);
                    Part(bow, PrimitiveType.Cube, Vector3.zero, new Vector3(0.035f, 0.4f, 0.04f), 0x8A5A2B);
                    Part(bow, PrimitiveType.Cube, new Vector3(0, 0.3f, -0.05f), new Vector3(0.03f, 0.26f, 0.03f), 0x8A5A2B).transform.localRotation = Quaternion.Euler(-24f, 0, 0);
                    Part(bow, PrimitiveType.Cube, new Vector3(0, -0.3f, -0.05f), new Vector3(0.03f, 0.26f, 0.03f), 0x8A5A2B).transform.localRotation = Quaternion.Euler(24f, 0, 0);
                    break;
                }
                case HandWeapon.SwordAndShield:
                    Sword(body, 0.36f);
                    Part(body, PrimitiveType.Cube, new Vector3(-0.08f, 0.32f, 0.14f), new Vector3(0.2f, 0.28f, 0.03f), cloth);
                    break;
                case HandWeapon.Longsword:
                    Sword(body, 0.5f);
                    break;
                case HandWeapon.Lance:
                    Part(body, PrimitiveType.Cylinder, new Vector3(0.19f, 0.53f, 0.04f), new Vector3(0.035f, 0.5f, 0.035f), Wood);
                    Part(body, PrimitiveType.Cube, new Vector3(0.19f, 1.06f, 0.04f), new Vector3(0.05f, 0.1f, 0.05f), Blade);
                    break;
                default:
                    Part(body, PrimitiveType.Cylinder, new Vector3(0.19f, 0.48f, 0), new Vector3(0.03f, 0.45f, 0.03f), Wood);
                    Part(body, PrimitiveType.Cube, new Vector3(0.19f, 0.96f, 0), new Vector3(0.05f, 0.09f, 0.05f), Blade);
                    break;
            }
        }

        // 오른손에 들어 위로 세운 칼
        static void Sword(Transform body, float length)
        {
            const float gripY = 0.36f;
            var pos = new Vector3(0.19f, gripY, 0.1f);
            Part(body, PrimitiveType.Cube, pos, new Vector3(0.035f, 0.1f, 0.035f), Leather);
            Part(body, PrimitiveType.Cube, pos + Vector3.up * 0.06f, new Vector3(0.04f, 0.025f, 0.15f), Blade);
            Part(body, PrimitiveType.Cube, pos + Vector3.up * (0.07f + length * 0.5f), new Vector3(0.025f, length, 0.05f), Blade);
        }

        // 다리가 짧은 말. 앞뒤 병사와 겹치지 않게 짧게 만들고, 편 색의 천을 덮는다.
        static void Horse(Transform root, uint cloth)
        {
            Part(root, PrimitiveType.Cube, new Vector3(0, 0.09f, 0.12f), new Vector3(0.17f, 0.18f, 0.06f), HorseCoat);
            Part(root, PrimitiveType.Cube, new Vector3(0, 0.09f, -0.12f), new Vector3(0.17f, 0.18f, 0.06f), HorseCoat);
            Part(root, PrimitiveType.Cube, new Vector3(0, 0.26f, 0), new Vector3(0.2f, 0.2f, 0.34f), HorseCoat);
            Part(root, PrimitiveType.Cube, new Vector3(0, 0.24f, -0.01f), new Vector3(0.23f, 0.2f, 0.3f), cloth);
            Part(root, PrimitiveType.Cube, new Vector3(0, 0.43f, 0.17f), new Vector3(0.09f, 0.24f, 0.11f), HorseCoat).transform.localRotation = Quaternion.Euler(20f, 0, 0);
            Part(root, PrimitiveType.Cube, new Vector3(0, 0.53f, 0.24f), new Vector3(0.09f, 0.1f, 0.18f), HorseCoat).transform.localRotation = Quaternion.Euler(20f, 0, 0);
        }

        static GameObject Part(Transform parent, PrimitiveType type, Vector3 pos, Vector3 scale, uint color)
        {
            var go = GameObject.CreatePrimitive(type);
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;
            var mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = LowPolyMaterials.Get(color);
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            return go;
        }

        static void Cone(Transform parent, Vector3 basePos, Quaternion rotation, float diameter, float height, uint color)
        {
            var go = LowPolyShapes.CreateCone("Cone", parent, Vector3.zero, diameter, height, 6, color);
            go.transform.localPosition = basePos;
            go.transform.localRotation = rotation;
        }
    }
}
