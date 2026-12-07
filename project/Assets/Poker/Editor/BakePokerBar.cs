using System.Linq;
using AllInSect;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class BakePokerBar
{
    public static void Save()
    {
        var scene = EditorSceneManager.OpenScene("Assets/Scenes/SampleScene.unity");
        if (scene.GetRootGameObjects().Any(obj => obj.GetComponent<PokerRoom>() != null))
            throw new System.InvalidOperationException("The scene already contains a poker bar.");
        var room = Group(null, "All-in-sect | Poker Bar").gameObject.AddComponent<PokerRoom>();
        var root = room.transform;
        var architecture = Group(root, "Room and woodwork");
        var bar = Group(root, "Bar and backlit bottles");
        var tableArea = Group(root, "Poker table and seats");
        var lighting = Group(root, "Pendant and room lights");
        var accents = Group(root, "Wall decor");

        AssetDatabase.CreateFolder("Assets/Poker", "Materials");
        var plaster = Mat("Forest plaster", 0x233B38);
        var wood = Mat("Walnut", 0x583727, .36f);
        var darkWood = Mat("Dark walnut", 0x302120, .3f);
        var brass = Mat("Aged brass", 0xB18548, .55f, .55f);
        var floorA = Mat("Floor - smoked oak", 0x413229, .3f);
        var floorB = Mat("Floor - umber oak", 0x4C382D, .3f);
        var floorC = Mat("Floor - warm oak", 0x533E33, .3f);
        var rug = Mat("Oxblood carpet", 0x542B30);
        var gold = Mat("Warm amber", 0xFFB861, .25f, 0, true);
        var teal = Mat("Mint neon", 0x75E3BF, .2f, 0, true);
        var glassA = Mat("Emerald glass", 0x3D8672, .82f);
        var glassB = Mat("Cognac glass", 0xB26B39, .75f);
        var glassC = Mat("Blue glass", 0x4A647D, .82f);
        var labels = Mat("Paper labels", 0xDFC59B);

        Box(architecture, "Floor backing", new(0,-.09f,0), new(6.6f,.16f,6.6f), darkWood);
        var floorPalette = new[] { floorA, floorB, floorC };
        for (int row = 0; row < 24; row++)
        for (int column = 0; column < 4; column++)
            Box(architecture, "Oak plank", new(-2.475f+column*1.65f,-.016f,-3.1625f+row*.275f),
                new(1.644f,.032f,.271f), floorPalette[(row*7+column*11+row/5)%3]);
        Box(architecture, "Ceiling", new(0,2.94f,0), new(6.6f,.16f,6.6f), darkWood);
        Wall(architecture,"North wall",new(0,0,3.25f),0,plaster,wood,darkWood,brass);
        Wall(architecture,"South wall",new(0,0,-3.25f),180,plaster,wood,darkWood,brass);
        Wall(architecture,"West wall",new(-3.25f,0,0),-90,plaster,wood,darkWood,brass);
        Wall(architecture,"East wall",new(3.25f,0,0),90,plaster,wood,darkWood,brass);
        Box(tableArea,"Carpet brass border",new(0,.004f,0),new(2.73f,.008f,3.26f),brass);
        Box(tableArea,"Carpet",new(0,.009f,0),new(2.69f,.01f,3.22f),rug);

        var tableMat = Mat("Poker table", 0xFFFFFF, .27f);
        tableMat.mainTexture = Resources.Load<Texture2D>("PokerFurniture/Table_BaseColor");
        EditorUtility.SetDirty(tableMat);
        var table = Model(tableArea,"Poker table","PokerFurniture/PokerTable",new(0,.013f,0),90,new(.56f,.48f,.56f),tableMat);
        var seatCloth = Mat("Chair upholstery", 0x77342A, .37f);
        room.viewpoints = new Transform[2];
        room.seatedCharacters = new GameObject[2];
        room.firstPersonCharacters = new GameObject[2];
        for (int i = 0; i < 2; i++)
        {
            var seat = Group(tableArea, i == 0 ? "Seat 1 | Spider" : "Seat 2 | Fly", new(0,0,i == 0 ? -.93f : .93f), i * 180);
            Model(seat,"Casino chair","PokerFurniture/CasinoChair",new(0,.014f,-.16f),0,Vector3.zero,seatCloth);
            string character = i == 0 ? "SPIDER_Grandpa" : "FLY_OfficeWorker";
            var skin = Mat(i == 0 ? "Spider palette" : "Fly palette", 0xFFFFFF, .15f);
            skin.mainTexture = Resources.Load<Texture2D>($"PokerCharacters/{character}_Palette");
            EditorUtility.SetDirty(skin);
            var actor = (GameObject)PrefabUtility.InstantiatePrefab(Resources.Load<GameObject>($"PokerCharacters/{character}_Seated"), seat);
            actor.transform.localPosition = new Vector3(0,.025f,0);
            Paint(actor, skin);
            room.seatedCharacters[i] = actor;
            if (i == 0)
            {
                var arms = (GameObject)PrefabUtility.InstantiatePrefab(
                    Resources.Load<GameObject>("PokerCharacters/SPIDER_Grandpa_FirstPersonArms"), seat);
                arms.transform.localPosition = actor.transform.localPosition;
                Paint(arms, skin);
                room.firstPersonCharacters[i] = arms;
            }
            room.viewpoints[i] = Group(seat,"First-person viewpoint",new(0,1.19f,-.015f));
            room.viewpoints[i].localRotation = Quaternion.Euler(24,0,0);
        }
        room.cardLayout = Group(table,"Cards centre");
        room.cardLayout.SetPositionAndRotation(new Vector3(0,.688f,0), Quaternion.identity);

        Box(bar,"Counter front",new(1.46f,.48f,2.18f),new(2.85f,.95f,.56f),darkWood);
        Box(bar,"Walnut counter top",new(1.46f,1.01f,2.14f),new(3.05f,.13f,.72f),wood);
        Box(bar,"Counter brass trim",new(1.46f,.925f,1.891f),new(2.87f,.027f,.052f),brass);
        Box(bar,"Foot rail",new(1.46f,.19f,1.77f),new(2.81f,.033f,.037f),brass);
        for (int n = 0; n < 12; n++)
            Box(bar,"Front slat",new(.16f+n*.235f,.51f,1.891f),new(.17f,.71f,.033f),wood);
        Box(bar,"Bottle cabinet",new(1.74f,1.77f,3.09f),new(2.48f,1.53f,.19f),darkWood);
        for (int shelf = 0; shelf < 3; shelf++)
        {
            float y = 1.18f+shelf*.45f;
            Box(bar,"Back-bar shelf",new(1.74f,y,2.95f),new(2.45f,.065f,.41f),wood);
            Box(bar,"Shelf lighting",new(1.74f,y-.044f,2.778f),new(2.32f,.016f,.022f),gold);
            for (int b = 0; b < 11; b++)
            {
                if ((b+shelf*3)%7 == 0) continue;
                var glass = new[] {glassA,glassB,glassC}[(b+shelf)%3];
                var bottle = Group(bar,"Bottle",new(.64f+b*.215f,y+.033f,2.95f));
                float h = .125f + ((b*3+shelf)%5)*.021f;
                Cylinder(bottle,"Body",new(0,h/2,0),.081f,h,glass);
                Cylinder(bottle,"Neck",new(0,h+.023f,0),.034f,.05f,glass);
                Cylinder(bottle,"Cap",new(0,h+.053f,0),.039f,.018f,brass);
                Cylinder(bottle,"Label",new(0,h*.45f,0),.083f,.047f,labels);
            }
        }
        for (int i = 0; i < 3; i++)
        {
            var stool = Group(bar,"Bar stool",new(.6f+i*.82f,0,1.47f));
            Cylinder(stool,"Base",new(0,.033f,0),.35f,.065f,darkWood);
            Cylinder(stool,"Leg",new(0,.34f,0),.062f,.65f,brass);
            Cylinder(stool,"Seat",new(0,.66f,0),.36f,.095f,seatCloth);
        }

        Sign(accents,"ALL-IN-SECT",new(-1.46f,1.88f,3.145f),0,wood,brass,teal);
        Sign(accents,"POKER ROOM",new(0,1.88f,-3.145f),180,wood,brass,gold);
        for (int side = -1; side <= 1; side += 2)
        for (int i = -1; i <= 1; i += 2)
        {
            var sconce = Group(lighting,"Wall sconce",new(side*3.13f,1.74f,i*1.74f),side*90);
            Box(sconce,"Brass plate",Vector3.zero,new(.19f,.39f,.05f),brass);
            Box(sconce,"Amber diffuser",new(0,.035f,-.045f),new(.11f,.24f,.06f),gold);
            LightAt(sconce,"Amber wall light",new(0,.04f,-.22f),LightType.Point,new Color(1,.65f,.38f),1.6f,3.2f);
        }
        for (int i = -1; i <= 1; i++)
        {
            var pendant = Group(lighting,"Poker pendant",new(i*.64f,0,0));
            Cylinder(pendant,"Cable",new(0,2.54f,0),.022f,.59f,darkWood);
            Cylinder(pendant,"Shade",new(0,2.215f,0),.37f,.15f,darkWood);
            Cylinder(pendant,"Brass rim",new(0,2.144f,0),.38f,.025f,brass);
            Cylinder(pendant,"Diffuser",new(0,2.127f,0),.314f,.011f,gold);
            var light = LightAt(pendant,"Warm pool on felt",new(0,2.08f,0),LightType.Spot,new Color(1,.82f,.62f),3.2f,4.8f);
            light.transform.localRotation = Quaternion.Euler(90,0,0);
            light.spotAngle = 91;
            light.shadows = i == 0 ? LightShadows.Soft : LightShadows.None;
        }
        LightAt(lighting,"Bar fill",new(1.25f,2.34f,2.5f),LightType.Point,new Color(1,.68f,.41f),2.2f,4.3f);
        LightAt(lighting,"Cool room fill",new(-1.5f,1.95f,-1.8f),LightType.Point,new Color(.43f,.69f,.73f),1.8f,5.4f);
        var directional = scene.GetRootGameObjects().Select(o => o.GetComponent<Light>()).First(l => l != null);
        directional.intensity = .25f;
        directional.color = new Color(.72f,.84f,1);
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(.29f,.25f,.23f);
        var camera = Camera.main;
        camera.fieldOfView = 65;
        camera.nearClipPlane = .035f;
        camera.transform.SetPositionAndRotation(room.viewpoints[0].position, room.viewpoints[0].rotation);
        room.playerCamera = camera;
        var client = room.gameObject.AddComponent<PokerTableClient>();
        var fields = new SerializedObject(client);
        fields.FindProperty("room").objectReferenceValue = room;
        fields.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets();
        EditorSceneManager.SaveScene(scene);
    }

    static void Wall(Transform parent,string name,Vector3 position,float angle,Material paint,Material wood,Material trim,Material brass)
    {
        var wall = Group(parent,name,position,angle);
        Box(wall,"Plaster",new(0,1.45f,.02f),new(6.52f,2.9f,.15f),paint);
        Box(wall,"Wood panelling",new(0,.47f,-.08f),new(6.5f,.94f,.07f),wood);
        Box(wall,"Chair rail",new(0,.965f,-.11f),new(6.5f,.055f,.10f),trim);
        Box(wall,"Brass inlay",new(0,.936f,-.145f),new(6.5f,.018f,.020f),brass);
        Box(wall,"Skirting",new(0,.064f,-.105f),new(6.5f,.13f,.10f),trim);
        Box(wall,"Crown",new(0,2.79f,-.116f),new(6.5f,.14f,.12f),trim);
        for (int i = -4; i <= 4; i++)
            Box(wall,"Panel stile",new(i*.78f,.46f,-.132f),new(.032f,.75f,.025f),trim);
    }

    static void Sign(Transform parent,string title,Vector3 position,float angle,Material wood,Material frame,Material ink)
    {
        var sign = Group(parent,title,position,angle);
        Box(sign,"Frame",Vector3.zero,new(1.86f,.63f,.063f),frame);
        Box(sign,"Signboard",new(0,0,-.039f),new(1.81f,.575f,.03f),wood);
        var text = Group(sign,"Lettering",new(0,.065f,-.059f)).gameObject.AddComponent<TextMesh>();
        text.text = title;
        text.anchor = TextAnchor.MiddleCenter;
        text.fontSize = 80;
        text.characterSize = .067f;
        text.color = ink.color;
        Box(sign,"Underline",new(0,-.136f,-.060f),new(1.16f,.013f,.014f),ink);
    }

    static Transform Model(Transform parent,string name,string resource,Vector3 position,float angle,Vector3 scale,Material mat)
    {
        var pivot = Group(parent,name);
        var model = (GameObject)PrefabUtility.InstantiatePrefab(Resources.Load<GameObject>(resource),pivot);
        var renderers = model.GetComponentsInChildren<MeshRenderer>();
        var bounds = renderers[0].bounds;
        foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
        model.transform.localPosition -= pivot.InverseTransformPoint(new Vector3(bounds.center.x,bounds.min.y,bounds.center.z));
        pivot.localPosition = position;
        pivot.localRotation = Quaternion.Euler(0,angle,0);
        pivot.localScale = scale == Vector3.zero ? Vector3.one*(.88f/bounds.size.y) : scale;
        Paint(model,mat);
        return pivot;
    }

    static void Paint(GameObject model,Material mat)
    {
        foreach (var renderer in model.GetComponentsInChildren<MeshRenderer>())
        {
            renderer.sharedMaterials = Enumerable.Repeat(mat,renderer.sharedMaterials.Length).ToArray();
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
        }
    }

    static Material Mat(string name,uint rgb,float smoothness = .2f,float metallic = 0,bool emission = false)
    {
        var color = new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
        var material = new Material(Shader.Find("Universal Render Pipeline/Lit")) {color = color};
        material.SetFloat("_Smoothness",smoothness);
        material.SetFloat("_Metallic",metallic);
        if (emission)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", (Color)color * 1.3f);
        }
        AssetDatabase.CreateAsset(material,$"Assets/Poker/Materials/{name}.mat");
        return material;
    }

    static Transform Group(Transform parent,string name,Vector3 position = default,float angle = 0)
    {
        var group = new GameObject(name).transform;
        group.SetParent(parent,false);
        group.localPosition = position;
        group.localRotation = Quaternion.Euler(0,angle,0);
        return group;
    }

    static void Box(Transform parent,string name,Vector3 position,Vector3 scale,Material mat) =>
        Shape(parent,name,PrimitiveType.Cube,position,scale,mat);

    static void Cylinder(Transform parent,string name,Vector3 position,float diameter,float height,Material mat) =>
        Shape(parent,name,PrimitiveType.Cylinder,position,new(diameter,height/2,diameter),mat);

    static void Shape(Transform parent,string name,PrimitiveType type,Vector3 position,Vector3 scale,Material mat)
    {
        var obj = GameObject.CreatePrimitive(type);
        obj.name = name;
        obj.transform.SetParent(parent,false);
        obj.transform.localPosition = position;
        obj.transform.localScale = scale;
        obj.GetComponent<MeshRenderer>().sharedMaterial = mat;
        Object.DestroyImmediate(obj.GetComponent<Collider>());
    }

    static Light LightAt(Transform parent,string name,Vector3 position,LightType type,Color color,float intensity,float range)
    {
        var light = Group(parent,name,position).gameObject.AddComponent<Light>();
        light.type = type;
        light.color = color;
        light.intensity = intensity;
        light.range = range;
        return light;
    }
}
