// Evaluate with Unity Pipeline script eval --file while CharacterMovementTest is in Play Mode.
using Wilds.Gameplay;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using System.IO;

void Check(bool ok, string message) { if(!ok) throw new Exception(message); }
Check(Application.isPlaying,"CharacterMovementTest must be in Play Mode");
var test = Object.FindFirstObjectByType<HumanoidMovementTest>();
Check(test!=null && test.clips.Length==28 && test.models.Length==5,"Incomplete test scene");
int samples=0;
for(int i=0;i<5;i++)
{
    test.SelectCharacter(i);
    var animator=test.ActiveAnimator;
    var previous=animator.cullingMode;
    animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
    try
    {
        Check(animator.isHuman && animator.avatar.isValid,"Invalid Humanoid "+i);
        Check(test.models.Count(m=>m.activeSelf)==1,"Multiple active characters");
        for(int c=0;c<test.clips.Length;c++)
        {
            int state=Animator.StringToHash("Base Layer.Clip_"+test.clips[c].name);
            Check(animator.HasState(0,state),"Missing state "+test.clips[c].name);
            foreach(float time in new[]{.25f,.75f})
            {
                animator.Play(state,0,time);animator.Update(0);
                var hand=animator.GetBoneTransform(HumanBodyBones.LeftHand);
                Check(hand!=null && float.IsFinite(hand.position.x) && float.IsFinite(hand.rotation.w),"Invalid pose "+test.clips[c].name);
            }
            samples++;
        }
    }
    finally { animator.cullingMode=previous; }
}
test.characterMenu.value=0;test.SelectCharacter(0);test.ResetPosition();
await Task.Delay(600);
Check(test.Grounded,"Character did not land on floor");
var up=Object.FindObjectsByType<TestMovementButton>(FindObjectsSortMode.None).Single(b=>b.direction==Vector2.up);
var pointer=new PointerEventData(EventSystem.current);
var start=test.transform.position;
ExecuteEvents.Execute(up.gameObject,pointer,ExecuteEvents.pointerDownHandler);
await Task.Delay(400);
ExecuteEvents.Execute(up.gameObject,pointer,ExecuteEvents.pointerUpHandler);
Check(Vector3.Distance(start,test.transform.position)>.3f,"Touch movement failed");
float floor=test.transform.position.y;
test.Jump();await Task.Delay(180);
Check(test.transform.position.y>floor+.15f,"Jump failed");
await Task.Delay(1500);
Check(test.Grounded,"Did not land after jump");
test.characterMenu.value=3;Check(test.CharacterIndex==3,"Character dropdown failed");
test.clipMenu.value=1;Check(test.Previewing,"Clip dropdown failed");
var movement=Object.FindObjectsByType<Button>(FindObjectsSortMode.None).Single(b=>b.name=="Movimiento");
movement.onClick.Invoke();Check(!test.Previewing,"Return button failed");
test.SelectCharacter(0);test.characterMenu.SetValueWithoutNotify(0);test.ResetPosition();
var report=$"PASS {samples} clip/avatar pairs, 280 pose samples, one active model, touch movement, jump/landing, character/clip dropdowns and return button";
File.WriteAllText("Tools/CharacterMovement/playmode-result.txt",report+"\n");
Debug.Log(report);
return report;
